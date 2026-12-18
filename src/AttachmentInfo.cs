using System;
using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>
    /// Attachment tooltip lines (ModHook.OnCreateTooltipLate): the slot it takes and the guns it fits. The lists follow
    /// what the slots really accept: the game's reserved lists (copied below from GunModDirectory, where they are
    /// private), ReservedMods' extra guns, our own onlyFor lists, and our guns that refuse a part they already have
    /// drawn. Another mod's attachment gets the slot line only: its restrictions are closures we cannot read.
    /// </summary>
    internal static class AttachmentInfo
    {
        // GunModDirectory.ALLOW_GUN_* (private): keep in step with the game on each update.
        private static readonly string[] GAME_PISTOL = { "printed_gun", "handmade_pistol", "heavy_handmade_pistol", "glock_receiver" };
        private static readonly string[] GAME_SMG = { "smg" };
        private static readonly string[] GAME_GRIP = { "smg", "shotgun" };
        private static readonly string[] GAME_10MM_PISTOL = { "heavy_handmade_pistol", "glock_receiver" };
        private static readonly string[] GAME_22 = { "printed_gun", "handmade_pistol" };
        private static readonly string[] GAME_STOCK = { "smg", "shotgun" };
        private static readonly string[] GAME_DOUBLE_BARREL = { "double_barrel_shotgun" };

        /// <summary>The game's reserved attachments and the guns they fit.</summary>
        private static readonly Dictionary<string, string[]> GAME_ONLY = new Dictionary<string, string[]>
        {
            { "pistol_switch", GAME_PISTOL },
            { "barrel", GAME_SMG },
            { "bipod", GAME_SMG },
            { "gl", GAME_SMG },
            { "grip", GAME_GRIP },
            { "mag_10mm", GAME_10MM_PISTOL },
            { "mag_10mm_high", GAME_10MM_PISTOL },
            { "mag_10mm_ext", GAME_10MM_PISTOL },
            { "mag_22", GAME_22 },
            { "mag_22_high", GAME_22 },
            { "mag_22_ext", GAME_22 },
            { "mag_10mm_smg", GAME_SMG },
            { "mag_10mm_smg_high", GAME_SMG },
            { "mag_10mm_smg_box", GAME_SMG },
            { "stock", GAME_STOCK },
            { "short_stock", GAME_STOCK },
            { "grip_express", GAME_GRIP },
            { "double_barrel_stock", GAME_DOUBLE_BARREL },
            { "double_barrel_pistol_grip", GAME_DOUBLE_BARREL },
        };

        /// <summary>The game's attachments that fit any moddable gun.</summary>
        private static readonly HashSet<string> GAME_ANY = new HashSet<string>
        {
            "rds", "rds_makeshift", "silencer", "silencer2", "silencer_makeshift", "compensator", "laser", "laser2",
            "laser_toy", "internal_springs", "internal_springs_improved", "trigger_group", "match_barrel", "ammo_display", "grip_gel",
            "scope_compact", "scope_variable", "sight_ar_reflex",
        };

        /// <summary>Our attachments: id -> onlyFor (null = any gun with the slot). Filled when each item is made.</summary>
        private static readonly Dictionary<string, string[]> OURS = new Dictionary<string, string[]>();

        public static void Restrict(string id, string[] onlyFor) => OURS[id] = onlyFor;

        public static void Register() => ModHook.OnCreateTooltipLate += AddLines;

        public static void Unregister() => ModHook.OnCreateTooltipLate -= AddLines;

        private static void AddLines(RichTextBuilder builder, GameItem item)
        {
            try
            {
                if (builder == null || item?.identifier == null || !item.IsTag(GunModHelper.WEAPON_MOD_TAG)) return;
                string slot = SlotName(item, out string slotTag);
                if (slot == null) return;
                builder.AddLine(Gsx.L("gsx_attach_slot", slot));
                string fits = FitsLine(item, slotTag);
                if (fits != null) builder.AddLine(fits);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Attachment tooltip: " + e);
            }
        }

        private static string SlotName(GameItem item, out string tag)
        {
            (string tag, string key)[] slots =
            {
                (GunModHelper.MOD_RAIL_TAG, "mech_gun_tag_rail"), (GunModHelper.MOD_UNDER_RAIL_TAG, "mech_gun_tag_underbarrel"),
                (GunModHelper.MOD_BARREL_TAG, "mech_gun_tag_barrel"), (GunModHelper.MOD_MAGAZINE_TAG, "mech_gun_tag_magazine"),
                (GunModHelper.MOD_STOCK_TAG, "mech_gun_tag_stock"), (GunModHelper.MOD_SPECIAL_TAG, null),
            };
            foreach (var (t, key) in slots)
            {
                if (!item.IsTag(t)) continue;
                tag = t;
                return key == null ? Gsx.L("gsx_attach_slot_special") : LocHelper.GetLocalizedMechanic(key);
            }
            tag = null;
            return null;
        }

        private static string FitsLine(GameItem item, string slotTag)
        {
            string id = item.identifier;
            string[] only;
            if (GAME_ONLY.TryGetValue(id, out string[] game))
            {
                var guns = new List<string>(game);
                string[] extra = ReservedMods.ExtraGuns(id);
                if (extra != null) guns.AddRange(extra);
                guns.RemoveAll(g => ReservedMods.IsUnfit(id, g));
                only = guns.ToArray();
            }
            else if (OURS.TryGetValue(id, out string[] ours))
            {
                only = ours;
            }
            else if (GAME_ANY.Contains(id))
            {
                only = null;
            }
            else
            {
                return null;   // another mod's attachment
            }

            bool suppressor = item.IsTag(GunModHelper.MOD_SUPPRESSOR_TAG);
            bool underbarrel = slotTag == GunModHelper.MOD_UNDER_RAIL_TAG;
            bool muzzle = slotTag == GunModHelper.MOD_BARREL_TAG;
            bool Refuses(string gun) => (suppressor && Array.IndexOf(Guns.REVOLVERS, gun) >= 0)
                || (underbarrel && Array.IndexOf(Guns.BUILT_IN_UNDERBARREL, gun) >= 0)
                || (muzzle && Array.IndexOf(Guns.NO_MUZZLE, gun) >= 0);

            if (only != null)
            {
                var names = new List<string>();
                foreach (string gun in only)
                {
                    if (!Refuses(gun)) names.Add(GunName(gun));
                }
                return Gsx.L("gsx_attach_only", string.Join(Gsx.L("gsx_attach_sep"), names));
            }
            var except = new List<string>();
            foreach (string gun in suppressor ? Guns.REVOLVERS : underbarrel ? Guns.BUILT_IN_UNDERBARREL : Array.Empty<string>())
            {
                except.Add(GunName(gun));
            }
            if (muzzle)
            {
                foreach (string gun in Guns.NO_MUZZLE) except.Add(GunName(gun));
            }
            return except.Count == 0 ? Gsx.L("gsx_attach_any") : Gsx.L("gsx_attach_any_except", string.Join(Gsx.L("gsx_attach_sep"), except));
        }

        private static string GunName(string id)
        {
            string name = id.StartsWith("gsx_", StringComparison.Ordinal) ? Gsx.L(id + "_name") : LocHelper.GetLocalizedItem("item_" + id + "_name");
            return name.TrimEnd('.', ' ');
        }
    }
}

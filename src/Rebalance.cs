using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>
    /// Updates items saved by an older version of the mod when a save loads: the game saves an item's tags (a chip's
    /// recipe) and value with it (SaveManager), so a change would otherwise only reach new items. Idempotent.
    ///  - chips: the current recipe is copied onto the saved one; a chip in a running print waits for a later load;
    ///  - gun values: replaced only when equal to the old base value (add a GunValues line per change);
    ///  - calibers: Blunderpipe and Riotbreaker 10mm -> 12 gauge, Pile Driver -> .45 AFP;
    ///  - Viper base stats (RestatViper), then guns printed with the base stats in OldStats (RestatSaved);
    ///  - recoil control of guns converted by the caliber kit (CapConverted), the game's guns included.
    /// </summary>
    internal static class Rebalance
    {
        /// <summary>Old base value -> current one, per gun.</summary>
        private static readonly Dictionary<string, (long old, long now)> GunValues = new Dictionary<string, (long, long)>
        {
            { Guns.POCKET_PISTOL, (150, 120) },
            { Guns.COMPACT_SMG, (330, 250) },
            { Crucible.ID, (1100, Crucible.VALUE) },
            { Guide.ITEM_ID, (40, Guide.VALUE) }, // the manual: not a gun, same rule
        };

        // Previous percentage bonuses, in StatTags order. Saved custom bonuses only migrate when the old pair matches.
        private static readonly Dictionary<string, (int[] stats, long value)> OldAttachments =
            new Dictionary<string, (int[], long)>
            {
                { GunMods.MUZZLE_BRAKE, (new[] { 0, 5, 0, 35, 0, 0 }, 70) },
                { GunMods.HEAVY_SUPPRESSOR, (new[] { -5, 40, 0, 30, -10, 0 }, 160) },
                { GunMods.ANGLED_GRIP, (new[] { 0, 0, 0, 15, 30, 0 }, 60) },
                { GunMods.TACTICAL_LIGHT, (new[] { 0, 15, 0, 0, 10, 15 }, 75) },
                { GunMods.FOLDING_STOCK, (new[] { 0, 0, 0, 30, -5, 15 }, 95) },
                { GunMods.POLISHED_SLIDE, (new[] { 0, 35, 0, 0, 0, 0 }, 80) },
                { GunMods.MATCH_TRIGGER, (new[] { 0, 0, 0, 0, 20, 20 }, 110) },
                { GunMods.REINFORCED_FRAME, (new[] { 0, 0, 30, 10, -10, 0 }, 120) },
                { GunMods.BAYONET, (new[] { 10, 30, 0, 0, -15, 0 }, 110) },
                { GunMods.ALLOY_LINER, (new[] { 0, 0, 40, 0, -15, 10 }, 280) },
                { GunMods.BALLISTIC_SIGHT, (new[] { 0, 15, -10, 0, 0, 50 }, 480) },
                { GunMods.MASTERKEY, (new[] { 50, 35, 20, 0, -75, 0 }, 185) },
                { GunMods.TASER_MODULE, (new[] { 0, 25, 0, 0, -20, 0 }, 80) },
            };

        private const int MAX_INPUTS = 4;
        private static readonly string[] IntTags = { "PROGRESS_ITEM_TARGET_TAG", "PROGRESS_ITEM_TARGET_ITEM_COUNT_TAG", "REQUIRED_ITEM_TYPE_COUNT_TAG" };
        private static readonly string[] StringTags = { "PROGRESS_ITEM_TARGET_ITEM_ID_TAG", "PROGRESS_ITEM_REQUIRED_MACHINE_TAG" };

        public static void Register() => ModHook.OnGameLoadedLate += Apply;

        public static void Unregister() => ModHook.OnGameLoadedLate -= Apply;

        private static void Apply()
        {
            EmporiumEntry store = EmporiumEntry.Instance;
            if (store == null) return;
            int chips = 0, guns = 0, busy = 0, benches = 0, makers = 0, retyped = 0, recalibered = 0, restated = 0, capped = 0;
            var fresh = new Dictionary<string, GameItem>();
            var updatedGuns = new HashSet<GameItem>();
            int attachments = 0;
            try
            {
                foreach (GameItem item in store.GetAllItems())
                {
                    if (item == null || item.identifier == null) continue;
                    if (!item.identifier.StartsWith("gsx_", System.StringComparison.Ordinal))
                    {
                        if (CapConverted(item)) capped++;
                        continue;
                    }
                    if (item.identifier == Bench.ID)
                    {
                        if (Bench.Migrate(item)) benches++;
                        continue;
                    }
                    if (Crates.IsCrate(item.identifier)) ContainerHelper.AddContainerTooltipTag(item);   // the tag is saved, so older crates lack it
                    if (OldAttachments.TryGetValue(item.identifier, out var oldAttachment))
                    {
                        try
                        {
                            GameItem attachmentModel = GetModel(item.identifier, fresh);
                            if (RestatAttachment(item, attachmentModel, oldAttachment.stats, oldAttachment.value))
                            {
                                attachments++;
                                GameItem gun = item.parentInventory?.GetParentItem();
                                if (gun != null && gun.IsTag("ADV_GUN_TAG")) updatedGuns.Add(gun);
                            }
                        }
                        catch (System.Exception e)
                        {
                            Gsx.Log.Error("Attachment balance: " + e);
                        }
                        continue;
                    }
                    if (item.IsTag("ADV_GUN_TAG") && item.IsTag("manufacturer"))
                    {
                        // the saved maker tag keeps the old value when Guns.Maker changes
                        string maker = Guns.Maker(item.identifier);
                        if (item.GetTagReadonly("manufacturer").GetString() != maker)
                        {
                            item.EnableManufacturer(maker);
                            makers++;
                        }
                    }
                    if (Retype(item)) retyped++;
                    if (RestatViper(item) | RestatSaved(item, fresh)) restated++;   // Viper first: from 2.1.1, then from 3.0.2
                    if (CapConverted(item)) capped++;   // after the restats, which take the kit's changes out first
                    if (Recaliber(item)) recalibered++;
                    if (GunValues.TryGetValue(item.identifier, out var value))
                    {
                        if (Caliber.IsConverted(item)) continue;   // a converted gun's value includes the kit, not the old base
                        if (item.unitValue == value.old)
                        {
                            item.SetValue(value.now);
                            guns++;
                        }
                        continue;
                    }
                    if (!item.IsTag("PRINTER_CHIP_TAG")) continue;
                    GameItem model = GetModel(item.identifier, fresh);
                    if (model == null) continue;
                    if (GeneralHelper.IsItemLocked(item))
                    {
                        if (!SameRecipe(item, model)) busy++;
                        continue;
                    }
                    // Metal and plastic chips are both one cell of the game's tool atlas: only the picture changes.
                    if (!item.useSpriteFromMod && !model.useSpriteFromMod && item.spriteAtlasPath == model.spriteAtlasPath
                        && item.spritePath != model.spritePath)
                    {
                        item.SetSprite(model.spriteAtlasPath, model.spritePath);
                    }
                    if (SameRecipe(item, model)) continue;
                    CopyRecipe(model, item);
                    chips++;
                }
                foreach (GameItem gun in updatedGuns)
                {
                    try { GunHelper.UpdateCurrentGunStats(gun); }
                    catch (System.Exception e) { Gsx.Log.Error("Attachment stats: " + e); }
                }
            }
            finally
            {
                foreach (GameItem m in fresh.Values)
                {
                    Gsx.Discard(m);
                }
            }
            if (attachments > 0) Gsx.Log.Log("Rebalance: " + attachments + " attachment(s) updated.");
            if (makers > 0) Gsx.Log.Log("Rebalance: " + makers + " gun(s) now show their maker (Guns.Maker).");
            if (recalibered > 0) Gsx.Log.Log("Rebalance: " + recalibered + " gun(s) now in .45 AFP / 12 gauge (Guns.CALIBER_2_0).");
            if (restated > 0) Gsx.Log.Log("Rebalance: " + restated + " gun(s) now have the current base stats.");
            if (capped > 0) Gsx.Log.Log("Rebalance: " + capped + " converted gun(s) now have at most " + Caliber.MAX_RECOIL + " recoil control.");
            if (retyped > 0) Gsx.Log.Log("Rebalance: " + retyped + " gun(s) now " + Guns.LOW_TIER + " (Guns.LOW_TIER).");
            if (benches > 0) Gsx.Log.Log("Rebalance: " + benches + " refurbishing bench(es) no longer take the module bay expansion kit.");
            if (chips + guns + busy > 0)
            {
                Gsx.Log.Log("Rebalance: " + chips + " chip(s) and " + guns + " gun(s) / manual(s) updated to the current recipes and values"
                    + (busy > 0 ? "; " + busy + " chip(s) in a running print left for a later load." : "."));
            }
        }

        private static GameItem GetModel(string id, Dictionary<string, GameItem> fresh)
        {
            if (fresh.TryGetValue(id, out GameItem model)) return model;
            // IDs from disabled lots must never hand back an empty template.
            model = DirectoryMaster.Has<GameItem>(id) ? DirectoryMaster.Item(id) : null;
            fresh[id] = model;
            return model;
        }

        private static bool RestatAttachment(GameItem item, GameItem model, int[] oldStats, long oldValue)
        {
            if (model == null || !item.IsTag("WEAPON_MOD_TAG") || !model.IsTag("WEAPON_MOD_TAG")) return false;
            bool changed = false;
            for (int i = 0; i < StatTags.Length; i++)
            {
                string tag = StatTags[i];
                string flatTag = "MOD_BASE_" + tag.Substring(4);
                int current = model.GetTagReadonly(tag).GetInt();
                int currentFlat = model.GetTagReadonly(flatTag).GetInt();
                int previous = oldStats[i];
                int previousFlat = GunMods.Base(previous);
                if (current == previous && currentFlat == previousFlat) continue;
                if (!item.IsTag(tag) || !item.IsTag(flatTag) || item.GetTagReadonly(tag).GetInt() != previous
                    || item.GetTagReadonly(flatTag).GetInt() != previousFlat) continue;
                item.ModifyTag(tag, state => state.SetInt(current));
                item.ModifyTag(flatTag, state => state.SetInt(currentFlat));
                changed = true;
            }
            if (item.unitValue == oldValue && model.unitValue != oldValue)
            {
                item.SetValue(model.unitValue);
                changed = true;
            }
            return changed;
        }

        /// <summary>Shotguns and long revolver saved in 10mm by an older version get their caliber tag.</summary>
        private static bool Recaliber(GameItem item)
        {
            if (!Guns.CALIBER_2_0.TryGetValue(item.identifier, out int caliber) || !item.IsTag("GUN_CALIBER_TAG")
                || item.GetTagReadonly("GUN_CALIBER_TAG").GetInt() != 10) return false;
            item.ModifyTag("GUN_CALIBER_TAG", state => state.SetInt(caliber));
            return true;
        }

        private static bool CapConverted(GameItem item)
        {
            if (!Caliber.IsConverted(item) || !Caliber.CapRecoil(item)) return false;
            GunHelper.UpdateCurrentGunStats(item);
            return true;
        }

        private static readonly string[] StatTags =
            { "GUN_FIREPOWER_TAG", "GUN_STYLE_TAG", "GUN_RELIABILITY_TAG", "GUN_RECOIL_TAG", "GUN_ERGONOMICS_TAG", "GUN_ACCURACY_TAG" };
        private const int STY = 1, REL = 2, REC = 3, ERG = 4, ACC = 5, MAX_PRINT_QUALITY = 300;
        private static readonly int[] ViperChanged = { STY, REL, REC, ERG, ACC };

        private static int[] ViperBase(bool old) => new[]
        {
            Guns.VIPER_FIREPOWER, old ? 20 : Guns.VIPER_STYLE, old ? 40 : Guns.VIPER_RELIABILITY, old ? 60 : Guns.VIPER_RECOIL,
            old ? 70 : Guns.VIPER_ERGONOMICS, old ? 30 : Guns.VIPER_ACCURACY,
        };

        /// <summary>Vipers saved with the old base stats (style 20, reliability 40, recoil 60, ergonomics 70, accuracy 30). The caliber kit's changes
        /// are taken out, then the print that made the gun is found: the game's quality then the Precision Nozzle, each a
        /// GunHelper.MultiplyBaseStat on all six stats (integer division). The current stats printed the same way replace the
        /// five that changed, and the kit's changes go back on (at most 2 points from the gun's true print, which the save
        /// does not always tell apart). Old and current Vipers differ in accuracy / firepower (1.67 against 0.83), so a
        /// second load leaves the gun alone. No print found (another mod's quality): proportional.</summary>
        private static bool RestatViper(GameItem item)
        {
            if (item.identifier != Guns.POCKET_PISTOL || !item.IsTag("ADV_GUN_TAG")) return false;
            try
            {
                int[] bare = Stats(item);
                bool kit = Caliber.IsConverted(item);
                if (kit) Kit(bare, item.identifier, -1);
                int[] old = ViperBase(true), now = ViperBase(false);
                // Old on both accuracy and ergonomics (2.1.1); anything else is left alone.
                if (bare[0] <= 0 || bare[ACC] * now[0] * 2 <= bare[0] * (old[ACC] + now[ACC])
                    || bare[ERG] * now[0] * 2 <= bare[0] * (old[ERG] + now[ERG])) return false;

                // Several prints can give the same saved stats (integer division): the middle one of them.
                var prints = new List<(int q, int n)>();
                for (int q = 0; q <= MAX_PRINT_QUALITY; q++)
                {
                    foreach (int n in Nozzles)
                    {
                        if (Same(Printed(old, q, n), bare)) prints.Add((q, n));
                    }
                }
                int[] result = prints.Count > 0 ? Printed(now, prints[prints.Count / 2].q, prints[prints.Count / 2].n) : null;
                if (result == null)
                {
                    result = (int[])bare.Clone();
                    foreach (int i in ViperChanged) result[i] = (int)System.Math.Round(bare[i] * (double)now[i] / old[i]);
                }
                if (kit) Kit(result, item.identifier, 1);
                foreach (int i in ViperChanged)
                {
                    int value = System.Math.Max(Caliber.MIN_STAT, result[i]);
                    item.ModifyTag(StatTags[i], state => state.SetInt(value));
                }
                GunHelper.UpdateCurrentGunStats(item);
                return true;
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("Viper stats update: " + e);
                return false;
            }
        }

        // Base stats before 3.0.3, in StatTags order.
        private static readonly Dictionary<string, int[]> OldStats = new Dictionary<string, int[]>
        {
            { Guns.POCKET_PISTOL, new[] { 18, 15, 35, 55, 50, 15 } },
            { Guns.COMPACT_SMG, new[] { 48, 42, 45, 45, 55, 35 } },
            { Guns.SERVICE_10, new[] { 34, 38, 55, 38, 55, 48 } },
            { Guns.FIVE_SEVEN, new[] { 30, 36, 46, 58, 52, 44 } },
        };
        private static readonly int[] Nozzles = { 0, 10, 20, 40 };   // Precision Nozzle steps, current and before 3.0.3

        /// <summary>Guns saved with the base stats in OldStats get the current ones, as in RestatViper but on all six stats.
        /// A converted gun's recoil may have been capped, so it is not compared. No print found: left alone, so a second
        /// load (current stats, which no old print gives) changes nothing.</summary>
        private static bool RestatSaved(GameItem item, Dictionary<string, GameItem> fresh)
        {
            if (!OldStats.TryGetValue(item.identifier, out int[] old) || !item.IsTag("ADV_GUN_TAG")) return false;
            try
            {
                GameItem model = GetModel(item.identifier, fresh);
                if (model == null) return false;
                int[] bare = Stats(item);
                bool kit = Caliber.IsConverted(item);
                if (kit) Kit(bare, item.identifier, -1);
                var prints = new List<(int q, int n)>();
                for (int q = 0; q <= MAX_PRINT_QUALITY; q++)
                {
                    foreach (int n in Nozzles)
                    {
                        int[] p = Printed(old, q, n);
                        if (kit) p[REC] = bare[REC];
                        if (Same(p, bare)) prints.Add((q, n));
                    }
                }
                if (prints.Count == 0) return false;
                int[] result = Printed(Stats(model), prints[prints.Count / 2].q, prints[prints.Count / 2].n);
                if (kit) Kit(result, item.identifier, 1);
                for (int i = 0; i < result.Length; i++)
                {
                    int value = System.Math.Max(Caliber.MIN_STAT, result[i]);
                    item.ModifyTag(StatTags[i], state => state.SetInt(value));
                }
                GunHelper.UpdateCurrentGunStats(item);
                return true;
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("Gun stats update: " + e);
                return false;
            }
        }

        private static int[] Stats(GameItem item)
        {
            var s = new int[StatTags.Length];
            for (int i = 0; i < s.Length; i++) s[i] = item.GetTagReadonly(StatTags[i]).GetInt();
            return s;
        }

        /// <summary>Adds (sign 1) or takes out (sign -1) the caliber kit's changes (Caliber.Convert).</summary>
        private static void Kit(int[] s, string id, int sign)
        {
            s[0] += sign * Caliber.FIREPOWER;
            s[REC] += sign * Caliber.RECOIL;
            if (Guns.IsPlastic(id)) s[REL] += sign * Caliber.PLASTIC_RELIABILITY;
        }

        private static int[] Printed(int[] stats, int quality, int nozzle)
        {
            var s = new int[stats.Length];
            for (int i = 0; i < s.Length; i++)
            {
                s[i] = stats[i] * (100 + quality) / 100;
                if (nozzle > 0) s[i] = s[i] * (100 + nozzle) / 100;
            }
            return s;
        }

        private static bool Same(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>Blunderpipe and Hornet saved as MAKESHIFT get their current tier (Guns.LOW_TIER).</summary>
        private static bool Retype(GameItem item)
        {
            if ((item.identifier != Guns.SLUG_GUN && item.identifier != Guns.COMPACT_SMG) || item.IsGameItemType(Guns.LOW_TIER)) return false;
            foreach (string tier in new[] { "MAKESHIFT", "LOWTECH" }) item.RemoveGameItemType(tier);
            item.SetGameItemType(Guns.LOW_TIER);
            return true;
        }

        private static IEnumerable<string> RecipeIntTags()
        {
            foreach (string t in IntTags) yield return t;
            for (int i = 0; i < MAX_INPUTS; i++) yield return "REQUIRED_ITEM_COUNT_" + i;
        }

        private static IEnumerable<string> RecipeStringTags()
        {
            foreach (string t in StringTags) yield return t;
            for (int i = 0; i < MAX_INPUTS; i++) yield return "REQUIRED_ITEM_ID_" + i;
        }

        private static bool SameRecipe(GameItem a, GameItem b)
        {
            if (a.IsTag("PROGRESS_ITEM_USE_ADDITIONAL_ITEMS") != b.IsTag("PROGRESS_ITEM_USE_ADDITIONAL_ITEMS")) return false;
            foreach (string t in RecipeIntTags())
            {
                if (a.IsTag(t) != b.IsTag(t) || (a.IsTag(t) && a.GetTagReadonly(t).GetInt() != b.GetTagReadonly(t).GetInt())) return false;
            }
            foreach (string t in RecipeStringTags())
            {
                if (a.IsTag(t) != b.IsTag(t) || (a.IsTag(t) && a.GetTagReadonly(t).GetString() != b.GetTagReadonly(t).GetString())) return false;
            }
            return true;
        }

        private static void CopyRecipe(GameItem from, GameItem to)
        {
            to.SetEnableDisableTag("PROGRESS_ITEM_USE_ADDITIONAL_ITEMS", from.IsTag("PROGRESS_ITEM_USE_ADDITIONAL_ITEMS"));
            foreach (string t in RecipeIntTags())
            {
                if (from.IsTag(t))
                {
                    int v = from.GetTagReadonly(t).GetInt();
                    to.ModifyTag(t, state => state.Enable().SetInt(v));
                }
                else to.DisableTag(t);
            }
            foreach (string t in RecipeStringTags())
            {
                if (from.IsTag(t))
                {
                    string v = from.GetTagReadonly(t).GetString();
                    to.ModifyTag(t, state => state.Enable().SetString(v));
                }
                else to.DisableTag(t);
            }
        }
    }
}

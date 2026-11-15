using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>
    /// Updates items saved by an older version of the mod when a save loads: the game saves an item's tags (a chip's
    /// recipe) and value with it (SaveManager), so a change would otherwise only reach new items. Idempotent.
    ///  - chips: the current recipe is copied onto the saved one; a chip in a running print waits for a later load;
    ///  - gun values: replaced only when equal to the old base value (add a GunValues line per change);
    ///  - calibers: Blunderpipe and Riotbreaker 10mm -> 12 gauge, Pile Driver -> .45 AFP.
    /// </summary>
    internal static class Rebalance
    {
        /// <summary>Old base value -> current one, per gun.</summary>
        private static readonly Dictionary<string, (long old, long now)> GunValues = new Dictionary<string, (long, long)>
        {
            { Guns.POCKET_PISTOL, (150, 120) },
            { Guns.COMPACT_SMG, (330, 250) },
            { Guide.ITEM_ID, (40, Guide.VALUE) }, // the manual: not a gun, same rule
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
            int chips = 0, guns = 0, busy = 0, benches = 0, makers = 0, retyped = 0, recalibered = 0;
            var fresh = new Dictionary<string, GameItem>();
            foreach (GameItem item in store.GetAllItems())
            {
                if (item == null || item.identifier == null || !item.identifier.StartsWith("gsx_", System.StringComparison.Ordinal)) continue;
                if (item.identifier == Bench.ID)
                {
                    if (Bench.Migrate(item)) benches++;
                    continue;
                }
                if (Crates.IsCrate(item.identifier)) ContainerHelper.AddContainerTooltipTag(item);   // the tag is saved, so older crates lack it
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
                if (!fresh.TryGetValue(item.identifier, out GameItem model))
                {
                    model = DirectoryMaster.Item(item.identifier);
                    fresh[item.identifier] = model;
                }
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
            if (makers > 0) Gsx.Log.Log("Rebalance: " + makers + " gun(s) now show their maker (Guns.Maker).");
            if (recalibered > 0) Gsx.Log.Log("Rebalance: " + recalibered + " gun(s) now in .45 AFP / 12 gauge (Guns.CALIBER_2_0).");
            if (retyped > 0) Gsx.Log.Log("Rebalance: " + retyped + " gun(s) now " + Guns.LOW_TIER + " (Guns.LOW_TIER).");
            if (benches > 0) Gsx.Log.Log("Rebalance: " + benches + " refurbishing bench(es) no longer take the module bay expansion kit.");
            if (chips + guns + busy > 0)
            {
                Gsx.Log.Log("Rebalance: " + chips + " chip(s) and " + guns + " gun(s) / manual(s) updated to the current recipes and values"
                    + (busy > 0 ? "; " + busy + " chip(s) in a running print left for a later load." : "."));
            }
        }

        /// <summary>Shotguns and long revolver saved in 10mm by an older version get their caliber tag.</summary>
        private static bool Recaliber(GameItem item)
        {
            if (!Guns.CALIBER_2_0.TryGetValue(item.identifier, out int caliber) || !item.IsTag("GUN_CALIBER_TAG")
                || item.GetTagReadonly("GUN_CALIBER_TAG").GetInt() != 10) return false;
            item.ModifyTag("GUN_CALIBER_TAG", state => state.SetInt(caliber));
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

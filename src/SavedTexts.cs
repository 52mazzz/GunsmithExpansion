using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>The game saves each item's name and texts as plain strings (SaveManager.EncodeNode) and restores them over
    /// the fresh item (DecodeNodesInternal), so an old save would keep old texts and the language they were made in. After
    /// each decode the mod's items get the texts of a fresh item of the same id, in the current language. Safe because the
    /// mod sets these texts only at creation and the game renames none of the mod's items.</summary>
    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DecodeNodes), new[] { typeof(System.Collections.Generic.List<SaveItemNode>) })]
    internal static class SavedTextsPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(SavedTextsPatch));

        // "locale|id" -> current texts of a fresh item
        private static readonly Dictionary<string, (string name, string desc, string flavor)> cache =
            new Dictionary<string, (string, string, string)>();

        private static void Postfix(GameItem __result)
        {
            if (__result == null) return;
            try
            {
                Refresh(__result);
                foreach (GameItem child in __result.FindAllChildItems()) Refresh(child);
            }
            catch (Exception e)
            {
                Gsx.Log?.Error("Saved item texts: " + e);
            }
        }

        private static void Refresh(GameItem item)
        {
            string id = item?.identifier;
            if (id == null || !id.StartsWith("gsx_", StringComparison.Ordinal)) return;
            string key = LocHelper.GetCurrentLocaleCode() + "|" + id;
            if (!cache.TryGetValue(key, out var texts))
            {
                GameItem fresh = DirectoryMaster.Item(id);   // a real item (GameObject, uniqueId): destroyed once read
                // an id the mod no longer has gives a nameless dummy (DirectoryMaster.Item): keep the save's texts
                bool ok = fresh != null && fresh.identifier == id && !string.IsNullOrEmpty(fresh.name);
                if (ok) texts = (fresh.name, fresh.shortDescription, fresh.flavorText);
                GraphUtils.DestroyIfUnplaced(fresh);
                if (!ok) return;
                cache[key] = texts;
            }
            if (!string.IsNullOrEmpty(texts.name)) item.name = texts.name;
            item.shortDescription = texts.desc;
            item.flavorText = texts.flavor;
            if (id == Production.AMMO_BATCH)
                item.ModifyTag("ADDITIONAL_EFFECT_STRING", state => state.Enable().SetString(Production.AmmoBatchEffect()));
            Caliber.Rename(item);   // "(10mm)" after the name of a converted gun
            ChemAmmo.Rename(item);   // a chemical round's traits after its name
        }
    }
}

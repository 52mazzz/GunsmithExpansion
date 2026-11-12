namespace GunsmithExpansion
{
    /// <summary>Crucible: the energy sword of DOOM Eternal, a collector's piece found alone in the collector's crate
    /// (Crates.OpenCollector). A melee weapon typed like the machete; high contraband, like the Malorian.</summary>
    internal static class Crucible
    {
        public const string ID = "gsx_crucible";
        /// <summary>Between the Aurora (900) and the Malorian (1600); Odin's melee budget climbs to 1500
        /// (StoreClientListWanted.CreateWanted4Normal). Crate alone at 5%: keeps the crate's contents under its resale floor.</summary>
        public const long VALUE = 1100;
        public const int CHANCE = 5;

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(ID, Create);
        }

        private static GameItem Create()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(ID).SetSpriteAndShapeFromMod(Gsx.MOD_ID, ID);
            item.name = Gsx.L(ID + "_name");
            item.shortDescription = Gsx.L(ID + "_desc");
            item.flavorText = Gsx.L(ID + "_flavor");
            item.SetValue(VALUE);
            item.SetGameItemType("WEAPON");
            item.SetGameItemType("MELEE_WEAPON");
            ContrabandHelper.InitContrabandItem(item, 3);
            HusbandryHelper.InitBladeItem(item);   // like the machete: a blade (sound, butchering)
            // its own sounds (right click, pick up, put down); the knife's blade_drag / blade_drop stay if they did not load
            item.soundSelect = ModSound("crucible_select") ?? "knife_select";
            item.soundDragStart = ModSound("crucible_drag") ?? item.soundDragStart;
            item.soundDragEnd = ModSound("crucible_drop") ?? item.soundDragEnd;
            return item;
        }

        /// <summary>The game's id of a sound in the mod's Sounds/ folder, or null if it is not loaded.</summary>
        private static string ModSound(string key)
        {
            LoadedMod mod = Gsx.Mod;
            return mod != null && mod.Sounds.TryGetValue(key, out UnityEngine.AudioClip clip) && clip != null
                ? ModHelper.GetSoundIdentifier(Gsx.MOD_ID, key) : null;
        }
    }
}

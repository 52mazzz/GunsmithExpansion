namespace GunsmithExpansion
{
    /// <summary>Reloads for .22 and 10mm, plus .45 AFP and 12 gauge rounds: the game defines those calibers
    /// (GunHelper.CALIBER_45AFP / CALIBER_12GAUGE) but ships no ammo, so ammo buyers would find nothing.</summary>
    internal static class Ammo
    {
        public const string AMMO_22_RELOAD = "gsx_ammo_22_reload";
        public const string AMMO_10_RELOAD = "gsx_ammo_10_reload";
        public const string AMMO_10_STEEL = "gsx_ammo_10_steel";
        public const string AMMO_45 = "gsx_ammo_45";
        public const string AMMO_12 = "gsx_ammo_12";
        public const string AMMO_220 = "gsx_ammo_220";   // ProbablyNuclear's caseless caliber; ours, so a save keeps it without that mod

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(AMMO_22_RELOAD, () => Make(AMMO_22_RELOAD, 12, 22, "NORMAL_AMMO", 1));
            dir.Add(AMMO_10_RELOAD, () => Make(AMMO_10_RELOAD, 20, 10, "NORMAL_AMMO", 1));
            dir.Add(AMMO_10_STEEL, () => Make(AMMO_10_STEEL, 34, 10, "ARMOR_PIERCING_AMMO", 2));
            dir.Add(AMMO_45, () => Make(AMMO_45, 36, 45, "NORMAL_AMMO", 1));
            dir.Add(AMMO_12, () => Make(AMMO_12, 40, 12, "NORMAL_AMMO", 1));
            dir.Add(AMMO_220, () => Make(AMMO_220, 20, 220, "NORMAL_AMMO", 2));
        }

        private static GameItem Make(string id, long value, int caliber, string ammoType, int contraband)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            item.name = Gsx.L(id + "_name");
            item.flavorText = Gsx.L(id + "_flavor");
            item.EnableManufacturer("spacer");
            item.SetValue(value);
            ContrabandHelper.InitContrabandItem(item, contraband);
            item.SetGameItemType("AMMUNITION");
            item.ModifyTag("GUN_CALIBER_TAG", state => state.Enable().SetInt(caliber));
            item.ModifyTag("AMMO_TYPE_TAG", state => state.Enable().SetString(ammoType));
            return item;
        }
    }
}

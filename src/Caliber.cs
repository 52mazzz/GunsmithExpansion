namespace GunsmithExpansion
{
    /// <summary>10mm caliber kit: a barrel, bolt and springs that the Refurbishing Bench fits overnight on a .22 gun, so it
    /// can fill the game's 10mm orders (they refuse a .22 gun, the Hornet included). The caliber and base stats are gun
    /// tags (GunHelper.InitGun), saved with the gun. It becomes what a 10mm gun is in the game: contraband II at least (a
    /// permit I no longer covers it), firepower +10 and recoil -15 like the game's .22 -> 10mm step (recoil control MAX_RECOIL
    /// at most), and a printed plastic gun -10 reliability. Limit: the magazine slot keeps its model's magazines (the game lists them by gun id).</summary>
    internal static class Caliber
    {
        public const string KIT = "gsx_caliber_kit_10";
        public const int KIT_VALUE = 75;
        public const int FIREPOWER = 10, RECOIL = -15, PLASTIC_RELIABILITY = -10, MIN_STAT = 5, MAX_RECOIL = 40;
        public const int FROM = 22, TO = 10, MIN_CONTRABAND = 2;

        /// <summary>Put on a converted gun: its name says 10mm (SavedTextsPatch renames mod guns after a load).</summary>
        public const string CONVERTED_TAG = "GSX_CALIBER_10_TAG";

        public static void RegisterItems(ModItemDirectory dir) => dir.Add(KIT, CreateKit);

        private static GameItem CreateKit()
        {
            GameItem kit = ItemDirectory.CreateEmptyItem(KIT).SetSpriteAndShapeFromMod(Gsx.MOD_ID, KIT);
            kit.name = Gsx.L(KIT + "_name");
            kit.shortDescription = Gsx.L(KIT + "_desc", FIREPOWER, -RECOIL, -PLASTIC_RELIABILITY, MAX_RECOIL);
            kit.flavorText = Gsx.L(KIT + "_flavor");
            kit.EnableManufacturer("spacer");
            kit.SetValue(KIT_VALUE);
            kit.SetGameItemType("MATERIAL");
            return kit;
        }

        // Not ProbablyNuclear's C20-R: its only magazine is .22.
        public static bool CanConvert(GameItem gun) =>
            gun != null && gun.IsTag("ADV_GUN_TAG") && gun.GetTagReadonly("GUN_CALIBER_TAG").GetInt() == FROM && !ProbablyNuclear.IsC20r(gun);

        public static bool IsConverted(GameItem gun) => gun != null && gun.IsTag(CONVERTED_TAG);

        public static void Convert(GameItem gun)
        {
            gun.ModifyTag("GUN_CALIBER_TAG", state => state.Enable().SetInt(TO));
            Add(gun, "GUN_FIREPOWER_TAG", FIREPOWER);
            Add(gun, "GUN_RECOIL_TAG", RECOIL);
            CapRecoil(gun);
            if (Guns.IsPlastic(gun.identifier)) Add(gun, "GUN_RELIABILITY_TAG", PLASTIC_RELIABILITY);
            GunHelper.UpdateCurrentGunStats(gun);
            gun.SetValue(gun.unitValue + KIT_VALUE);
            gun.EnableTag(CONVERTED_TAG);
            Rename(gun);
            RaiseContraband(gun);
        }

        /// <summary>A 10mm round in a .22 frame is no steadier than the game's 10mm guns: without this cap a steady .22
        /// (Nestfire 65, Five-Seven 58) out-paid the Glock and SMG on handling orders. Rebalance caps guns converted before.</summary>
        public static bool CapRecoil(GameItem gun)
        {
            if (gun.GetTagReadonly("GUN_RECOIL_TAG").GetInt() <= MAX_RECOIL) return false;
            gun.ModifyTag("GUN_RECOIL_TAG", state => state.SetInt(MAX_RECOIL));
            return true;
        }

        private static void Add(GameItem gun, string tag, int delta)
        {
            int now = gun.GetTagReadonly(tag).GetInt();
            gun.ModifyTag(tag, state => state.SetInt(System.Math.Max(MIN_STAT, now + delta)));
        }

        /// <summary>"Viper .22 (10mm)". SavedTextsPatch calls it again after a load.</summary>
        public static void Rename(GameItem gun)
        {
            if (!IsConverted(gun) || string.IsNullOrEmpty(gun.name)) return;
            string suffix = Gsx.L("caliber_converted_name", "");
            if (!gun.name.EndsWith(suffix.Trim(), System.StringComparison.Ordinal)) gun.name = Gsx.L("caliber_converted_name", gun.name);
            // the model's description still names .22 (the Nestfire's own text too)
            string note = Gsx.L("caliber_converted_desc");
            if (gun.shortDescription != null && !gun.shortDescription.EndsWith(note, System.StringComparison.Ordinal))
                gun.shortDescription += "\n" + note;
        }

        /// <summary>At least contraband II, like the game's 10mm guns. A gun a permit covered (RESTRICTED_N) goes back to
        /// contraband first, so a permit of its new level covers it again, as for a new gun.</summary>
        private static void RaiseContraband(GameItem gun)
        {
            PermitHelper.RemoveRestrictedClass(gun);
            if (ContrabandHelper.GetContrabandLevel(gun) < MIN_CONTRABAND) ContrabandHelper.InitContrabandItem(gun, MIN_CONTRABAND);
            if (PlayerStore.Instance != null) PermitHelper.OnNewItemCreated(gun);
        }
    }
}

using System;

namespace GunsmithExpansion
{
    /// <summary>Fourteen attachments built like GunModDirectory: a slot tag, a percentage bonus (InitGunMod) and a flat base
    /// bonus (InitGunModBaseStats). Stat order: firepower, style, reliability, recoil, ergonomics, accuracy. They fit every
    /// moddable gun, other mods' included, except the reserved ones (onlyFor, like GunModHelper.AllowOnlyWeapon).</summary>
    internal static class GunMods
    {
        internal const string ReliabilityGroup = "internal_springs";

        public const string HOLO_SIGHT = "gsx_holo_sight";
        public const string SCOPE_2X = "gsx_scope_2x";
        public const string MUZZLE_BRAKE = "gsx_muzzle_brake";
        public const string HEAVY_SUPPRESSOR = "gsx_heavy_suppressor";
        public const string ANGLED_GRIP = "gsx_angled_grip";
        public const string TACTICAL_LIGHT = "gsx_tactical_light";
        public const string MAG_10_EXT = "gsx_mag_10_ext";
        public const string FOLDING_STOCK = "gsx_folding_stock";
        public const string POLISHED_SLIDE = "gsx_polished_slide";
        public const string MATCH_TRIGGER = "gsx_match_trigger";
        public const string GOLD_INLAY = "gsx_gold_inlay";
        public const string REINFORCED_FRAME = "gsx_reinforced_frame";
        public const string OVERPRESSURE_KIT = "gsx_overpressure_kit";
        public const string BAYONET = "gsx_bayonet";
        /// <summary>High-end attachments from Perfect Purity ingots (RareMaterials.cs): printed only, chips at Vex's.</summary>
        public const string ALLOY_LINER = "gsx_alloy_liner";
        public const string BALLISTIC_SIGHT = "gsx_ballistic_sight";
        public const string MASTERKEY = "gsx_masterkey";
        public const string TASER_MODULE = "gsx_taser_module";

        private enum Slot { Rail, Barrel, Suppressor, Underbarrel, Magazine, Stock, Special }

        public static void RegisterItems(ModItemDirectory dir)
        {
            // Balance: one stat per accessory stays near the best vanilla one (style 40, reliability 25, recoil 50, ergonomics 30,
            // accuracy 35); rank 0 at or under it, rank 1 up to +10 with a drawback, rank 3 up to +10-15 with a drawback and a high price.
            //                                         slot              value  fp  sty  rel  rec  erg  acc   (rank at Vex)
            dir.Add(HOLO_SIGHT,       () => Mod(HOLO_SIGHT,       Slot.Rail,        90,   0,  10,   0,   0,   0,  30));            // 0
            dir.Add(SCOPE_2X,         () => Mod(SCOPE_2X,         Slot.Rail,       140,   0,   0,   0,   0, -15,  45));            // 1
            dir.Add(MUZZLE_BRAKE,     () => Mod(MUZZLE_BRAKE,     Slot.Barrel,       70,   0,   5,   0,  25,   0,   0));            // 0
            dir.Add(HEAVY_SUPPRESSOR, () => Mod(HEAVY_SUPPRESSOR, Slot.Suppressor, 160,  -5,  35,   0,  30, -10,   0));            // 2
            dir.Add(ANGLED_GRIP,      () => Mod(ANGLED_GRIP,      Slot.Underbarrel,  60,   0,   0,   0,  10,  25,   0, Guns.GRIP_GUNS)); // 0
            dir.Add(TACTICAL_LIGHT,   () => Mod(TACTICAL_LIGHT,   Slot.Underbarrel,  75,   0,  10,   0,   0,   5,  10));            // 0
            dir.Add(MAG_10_EXT,       () => Mod(MAG_10_EXT,       Slot.Magazine,    85,  35,  10,   0,   0, -10,   0, Guns.MAGAZINE_10)); // 0
            dir.Add(FOLDING_STOCK,    () => Mod(FOLDING_STOCK,    Slot.Stock,        95,   0,   0,   0,  30,  -5,   5, Guns.STOCK_GUNS)); // 1
            dir.Add(POLISHED_SLIDE,   () => Mod(POLISHED_SLIDE,   Slot.Special,      80,   0,  15,   0,   0,   0,   0
                , Guns.SLIDE_GUNS
                ));            // 0
            dir.Add(MATCH_TRIGGER,    () => Mod(MATCH_TRIGGER,    Slot.Special,    110,   0,   0,   0,   0,  15,  15));            // 1
            dir.Add(GOLD_INLAY,       () => Mod(GOLD_INLAY,       Slot.Special,    250,   0,  50,  -5,   0,   0,   0));            // 3
            dir.Add(REINFORCED_FRAME, () => Mod(REINFORCED_FRAME, Slot.Special,    120,   0,   0,  30,   5, -10,   0));            // 1
            dir.Add(OVERPRESSURE_KIT, () => Mod(OVERPRESSURE_KIT, Slot.Special,    150,  45,   0, -30, -20,   0,   0));            // 3
            // Liner: the best reliability, but heavier. Ballistic sight: the best accuracy, but fragile.
            dir.Add(ALLOY_LINER,      () => Mod(ALLOY_LINER,      Slot.Special,    280,   0,   0,  40,   0, -15,   0));            // 3
            dir.Add(BALLISTIC_SIGHT,  () => Mod(BALLISTIC_SIGHT,  Slot.Rail,       480,   0,   5, -10,   0,   0,  50));            // 3
            // Value 100 fits the rank-2 melee budget at normal retail markup.
            dir.Add(BAYONET,          () => Melee(Mod(BAYONET, Slot.Barrel,     100,   0,  25,   0,   0, -15,   0, Guns.BAYONET_GUNS))); // 2
            // Less firepower than the grenade launcher, with a smaller handling penalty.
            dir.Add(MASTERKEY,        () => Mod(MASTERKEY, Slot.Underbarrel, 150,  55,  20,   0,   0, -60,   0, Guns.MASTERKEY_GUNS)); // 3
            // The compact taser trades handling for style.
            dir.Add(TASER_MODULE,     () => Mod(TASER_MODULE, Slot.Underbarrel,  80,   0,  15,   0,   0, -15,   0, Guns.LONG_UNDERBARREL_GUNS)); // 2

            // Two cosmetic finishes cannot share a gun.
            GunModHelper.RegisterExclusiveGroup("gsx_finish", POLISHED_SLIDE, GOLD_INLAY);
            GunModHelper.RegisterExclusiveGroup(ReliabilityGroup, REINFORCED_FRAME
                , ALLOY_LINER
            );

            // These game guns have no overlay anchors for our visible attachments: they would mount unseen.
            foreach (string gun in new[] { "decker_smg", "stinger_smg", "double_barrel_shotgun" })
                foreach (string id in new[] { HOLO_SIGHT, SCOPE_2X, MUZZLE_BRAKE, HEAVY_SUPPRESSOR, TACTICAL_LIGHT, BALLISTIC_SIGHT })
                    ModHelper.SetGunModCompatibility(Gsx.MOD_ID, gun, id, false);
        }

        private static GameItem Mod(string id, Slot slot, long value,
            int firepower, int style, int reliability, int recoil, int ergonomics, int accuracy,
            string[] onlyFor = null)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            item.name = Gsx.L(id + "_name");
            item.shortDescription = Gsx.L(id + "_desc");
            item.unitValue = value;

            switch (slot)
            {
                case Slot.Rail: GunModHelper.InitGunModRail(item); break;
                case Slot.Barrel: GunModHelper.InitGunModBarrel(item); break;
                case Slot.Suppressor: GunModHelper.InitGunModBarrel(item, isSuppressor: true); break;
                case Slot.Underbarrel: GunModHelper.InitGunModUnderRail(item); break;
                case Slot.Magazine: GunModHelper.InitGunModMagazine(item); break;
                case Slot.Stock: GunModHelper.InitGunModStock(item); break;
                default: GunModHelper.InitGunModSpecial(item); break;
            }

            GunModHelper.InitGunMod(item, firepower, style, reliability, recoil, ergonomics, accuracy);
            GunModHelper.InitGunModBaseStats(item, Base(firepower), Base(style), Base(reliability), Base(recoil), Base(ergonomics), Base(accuracy));
            if (onlyFor != null)
            {
                GunModHelper.AllowOnlyWeapon(onlyFor, item);
            }
            AttachmentInfo.Restrict(id, onlyFor);
            Overlays.InitAttachment(item);
            return item;
        }

        /// <summary>Typed like the vanilla knives (MeleeWeaponItemDirectory) so "MELEE_WEAPON" buyers take it; not contraband.</summary>
        private static GameItem Melee(GameItem item)
        {
            item.SetGameItemType("WEAPON");
            item.SetGameItemType("MELEE_WEAPON");
            return item;
        }

        /// <summary>Flat bonus, about 30% of the percentage one (the vanilla ratio).</summary>
        internal static int Base(int percent) => (int)Math.Round(percent * 0.3, MidpointRounding.AwayFromZero);
    }
}

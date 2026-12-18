using System;
using System.Collections.Generic;
using System.Linq;

namespace GunsmithExpansion
{
    /// <summary>
    /// The mod's new firearms, built like the vanilla guns (GunsItemDirectory): same mod window, slots and tags, so
    /// vanilla buyers, repairs, permits and attachments work on them.
    /// </summary>
    internal static class Guns
    {
        public const string POCKET_PISTOL = "gsx_pocket_pistol";
        public const string SERVICE_10 = "gsx_service_10";
        public const string HAND_CANNON = "gsx_hand_cannon";
        public const string COMPACT_SMG = "gsx_compact_smg";
        public const string CARBINE = "gsx_carbine";
        public const string SLUG_GUN = "gsx_slug_gun";
        public const string GILDED_PISTOL = "gsx_gilded_pistol";
        /// <summary>Malorian Arms 3516: homage to Cyberpunk 2077 (Johnny Silverhand's gun). Collector crates only.</summary>
        public const string MALORIAN = "gsx_malorian";
        /// <summary>Less-lethal guns (LessLethal.cs): not contraband, no permit needed until a conversion kit is fitted.</summary>
        public const string LL_PISTOL = "gsx_ll_pistol";
        public const string RIOT_GUN = "gsx_riot_gun";
        /// <summary>Snub-nosed revolver: concealable rank-3 gun in 7 cells (pistols: 10), for "concealed carry" orders.</summary>
        public const string SNUB_REVOLVER = "gsx_snub_revolver";
        /// <summary>FR1-ES, the smart pistol with a foul-mouthed AI (Fries.cs): sold once by Marco, stolen.</summary>
        public const string FRIES = "gsx_fries";
        /// <summary>Five-Seven: Vanta Armory's high-velocity .22 pistol, modelled on the FN Five-seveN. Rank 2, 20 rounds.</summary>
        public const string FIVE_SEVEN = "gsx_five_seven";
        /// <summary>High-end rank-3 guns, printed from Perfect Purity metal ingots (RareMaterials.cs).
        /// Their own magazine: no magazine slot. Drawn without a stock: the game's stocks fit (ReservedMods).</summary>
        public const string LANCET = "gsx_lancet";
        public const string STAMPEDE = "gsx_stampede";
        public const string BASTION = "gsx_bastion";

        /// <summary>.22 guns with a detachable magazine under the frame (not the derringer or the PDW).</summary>
        public static readonly string[] CALIBER_22 = { "printed_gun", "handmade_pistol", FIVE_SEVEN };

        /// <summary>10mm guns with a magazine well for the extended magazine (not revolvers, broomhandle, double barrel).</summary>
        public static readonly string[] MAGAZINE_10 = { "heavy_handmade_pistol", "glock_receiver", "smg", CARBINE, FRIES };

        /// <summary>Guns with a handguard or pump that takes a foregrip. Not the Bastion: its magazine is right behind a
        /// 20 px handguard.</summary>
        public static readonly string[] GRIP_GUNS = { "smg", "shotgun", CARBINE,
            LANCET, STAMPEDE,
        };

        /// <summary>Guns with a stock socket (the bullpup and PDW have their own, the sawn-off a pistol grip).</summary>
        public static readonly string[] STOCK_GUNS = { "smg", "shotgun", LANCET, STAMPEDE };   // Bastion: moulded stock, drawn

        /// <summary>Guns with a slide, the only ones the polished slide fits: the game's pistols, mod semi-autos, Hornet.</summary>
        public static readonly string[] SLIDE_GUNS = { "printed_gun", "handmade_pistol", "heavy_handmade_pistol", "glock_receiver",
            SERVICE_10, MALORIAN, LL_PISTOL, FRIES, COMPACT_SMG,
            FIVE_SEVEN,
        };

        public static readonly string[] BAYONET_GUNS = { "smg", "shotgun", CARBINE,
            LANCET, BASTION, STAMPEDE,
        };

        /// <summary>Revolvers: gas escapes at the cylinder gap, so suppressors do next to nothing (only gas-seal revolvers
        /// like the Nagant M1895 can take one). Muzzles take brakes and compensators. Saves keep a mounted suppressor:
        /// SaveManager re-attaches children with UncheckedAccept. The vanilla revolver takes no attachment.</summary>
        public static readonly string[] REVOLVERS = { HAND_CANNON, GILDED_PISTOL, SNUB_REVOLVER };

        /// <summary>Guns whose drawing already fills the underbarrel spot (FR1-ES and Malorian: a light module, Hornet: a
        /// vertical foregrip). The slot stays (saves keep slot order) but takes nothing; ReservedMods.ReturnUnfit takes
        /// off what older versions let in.</summary>
        public static readonly string[] BUILT_IN_UNDERBARREL = { FRIES, MALORIAN, COMPACT_SMG };

        /// <summary>Over-under derringers: no threaded muzzles, the two bores too close for a device each, and gas vented
        /// into the upper barrel. The barrel slot stays (saves keep slot order) but takes nothing; ReservedMods.ReturnUnfit
        /// takes off what older versions let in.</summary>
        public static readonly string[] NO_MUZZLE = { POCKET_PISTOL };

        /// <summary>Long guns with room under the handguard for an underbarrel shotgun or taser module.</summary>
        public static readonly string[] LONG_UNDERBARREL_GUNS = { "smg", CARBINE,
            LANCET,
        };

        public static readonly string[] MASTERKEY_GUNS = LONG_UNDERBARREL_GUNS;   // declared after it: static init order

        public static readonly string[] METAL_PRINTED = { SLUG_GUN, HAND_CANNON, SERVICE_10, CARBINE, SNUB_REVOLVER, FIVE_SEVEN };

        public static readonly string[] PLASTIC_PRINTED = { POCKET_PISTOL, COMPACT_SMG,
        };

        /// <summary>Type of the Blunderpipe and the Hornet: LOWTECH like the game's handmade pistols, so the private
        /// contractor takes them (StoreClientListTierWeapon refuses MAKESHIFT). The Viper stays MAKESHIFT like the game's
        /// printed gun. Saves: Rebalance.Retype.</summary>
        public const string LOW_TIER = "LOWTECH";

        public static bool IsPlastic(string id) => id == "printed_gun" || Array.IndexOf(PLASTIC_PRINTED, id) >= 0;

        /// <summary>Set on every Longsight built with its rail slot. A saved one without it predates the slot: its parts'
        /// slot numbers are moved on load (SavedShapes, RailSlot).</summary>
        public const string RAIL_TAG = "GSX_CARBINE_RAIL_TAG";

        private static readonly HashSet<string> NO_RAIL = new HashSet<string> {
        };

        /// <summary>Manufacturer tags used by the tooltip and collector orders.</summary>
        public static string Maker(string id)
        {
            if (LessLethal.IsLessLethal(id)) return "blueshield";
            switch (id)
            {
                case FIVE_SEVEN: return Makers.VANTA;
                case POCKET_PISTOL: case COMPACT_SMG: return "spacer";
                case HAND_CANNON: case SNUB_REVOLVER: case SLUG_GUN: case GILDED_PISTOL: return Makers.REDBRIAR;
                case SERVICE_10: case CARBINE: return "echelon";
                case LANCET: return Makers.VANTA;
                case STAMPEDE: return Makers.REDBRIAR;
                case BASTION: return "echelon";
                default: return "meridian";   // Malorian, FR1-ES
            }
        }

        // Viper base stats. Printed New (+30%), the old 40 / 60 / 70 filled tier-2 reliability orders like a Glock and, with
        // the 10mm caliber kit, tier-3 handling orders above the game's SMG. Plastic: less reliable than the Mk. III (42).
        // Saved Vipers are updated by Rebalance.
        public const int VIPER_FIREPOWER = 18, VIPER_STYLE = 15, VIPER_RELIABILITY = 28, VIPER_RECOIL = 55, VIPER_ERGONOMICS = 50, VIPER_ACCURACY = 15;

        public static void RegisterItems(ModItemDirectory dir)
        {
            // Viper 120 like the vanilla Nestfire, Hornet 250 under the vanilla SMG (280); filament cost in Printing.Plastic.
            dir.Add(POCKET_PISTOL, () => Gun(POCKET_PISTOL, "MAKESHIFT", 120, 1, Sound.Pistol, "pistol_reload_light",
                firepower: VIPER_FIREPOWER, style: VIPER_STYLE, reliability: VIPER_RELIABILITY, recoil: VIPER_RECOIL, ergonomics: VIPER_ERGONOMICS, accuracy: VIPER_ACCURACY,
                caliber: 22, repair: 100)); // a derringer: no sights, short bores; at 15 accuracy New it misses the general rank 1 order
            // Contraband 2 (permit II), the firepower pick of tier 2: in Good condition it meets every tier-2 firepower bonus
            // (max 38) but not the tier-3 minimum (59). The shotguns take 12 gauge and the long revolver .45 AFP like the
            // game's own (Ammo.cs sells the rounds), so they do not fill 10mm orders.
            dir.Add(SLUG_GUN, () => Gun(SLUG_GUN, LOW_TIER, 210, 2, Sound.Heavy, null,
                firepower: 38, style: 10, reliability: 30, recoil: 15, ergonomics: 25, accuracy: 20, caliber: 12, repair: 120));
            dir.Add(SERVICE_10, () => Gun(SERVICE_10, "MIDLINE", 240, 2, Sound.Pistol, "pistol_reload",
                firepower: 32, style: 38, reliability: 46, recoil: 38, ergonomics: 52, accuracy: 46, caliber: 10, repair: 70));
            dir.Add(COMPACT_SMG, () => Gun(COMPACT_SMG, LOW_TIER, 250, 3, Sound.Heavy, "smg_reload",
                firepower: 48, style: 42, reliability: 38, recoil: 45, ergonomics: 55, accuracy: 35, caliber: 22, repair: 50));
            dir.Add(HAND_CANNON, () => Gun(HAND_CANNON, "MIDLINE", 400, 3, Sound.Gun, "pistol_reload",
                firepower: 62, style: 58, reliability: 40, recoil: 15, ergonomics: 30, accuracy: 45, caliber: 45, repair: 50));
            dir.Add(CARBINE, () => Gun(CARBINE, "MIDLINE", 520, 3, Sound.Heavy, "smg_reload",
                firepower: 55, style: 48, reliability: 62, recoil: 52, ergonomics: 40, accuracy: 75, caliber: 10, repair: 45));
            dir.Add(MALORIAN, () => Gun(MALORIAN, "MIDLINE", 1600, 3, Sound.Gun, "pistol_reload",
                firepower: 72, style: 98, reliability: 70, recoil: 28, ergonomics: 48, accuracy: 70, caliber: 10, repair: 40));
            dir.Add(GILDED_PISTOL, () => Gun(GILDED_PISTOL, "MIDLINE", 900, 2, Sound.Pistol, "pistol_reload",
                firepower: 40, style: 95, reliability: 50, recoil: 38, ergonomics: 52, accuracy: 52, caliber: 10, repair: 60));
            // Rank 3 for its concealed power: in Good condition it passes the concealed-carry order's minimum (firepower > 44)
            // but none of the rank 3 firepower orders (> 59); short barrel, poor aim.
            dir.Add(SNUB_REVOLVER, () => Gun(SNUB_REVOLVER, "MIDLINE", 360, 3, Sound.Gun, null,
                firepower: 46, style: 40, reliability: 55, recoil: 20, ergonomics: 65, accuracy: 28, caliber: 10, repair: 60));
            // Rank 2 like the Sentinel Mk. III and the revolver: the smart sight aims for you (accuracy 68), the chatter
            // sells (style 55), but the buggy AI fails rank 2 reliability 32 orders until refurbished (Good 30, Excellent 34).
            dir.Add(FRIES, () => Fries.Track(Gun(FRIES, "MIDLINE", 280, 2, Sound.Pistol, "pistol_reload",
                firepower: 32, style: 55, reliability: 30, recoil: 45, ergonomics: 50, accuracy: 68, caliber: 10, repair: 70)));
            // Rank 2 like the Sentinel 10: .22 so it takes .22 magazines (and the 10mm kit); recoil and
            // reliability (42) no better than the Mk. III, under every rank 3 minimum (firepower 57-59, reliability 59).
            dir.Add(FIVE_SEVEN, () => Gun(FIVE_SEVEN, "MIDLINE", 260, 2, Sound.Pistol, "pistol_reload_light",
                firepower: 30, style: 36, reliability: 42, recoil: 42, ergonomics: 52, accuracy: 44, caliber: 22, repair: 65));
            // High-end rank 3: in Good condition each meets the rank 3 minimums (firepower 59, reliability 59). Values are
            // 2.5 to 3.2 x their materials (Printing.Metal): perfect ingot 150, electronic parts 33. Lancet and Stampede:
            // style and recoil set so that the game's full stock brings back their old fixed-stock values.
            dir.Add(LANCET, () => Animated(Gun(LANCET, "MIDLINE", 1100, 3, Sound.Gun, null,
                firepower: 60, style: 48, reliability: 72, recoil: 35, ergonomics: 46, accuracy: 88, caliber: 22, repair: 35),
                90, Hold(LANCET, 25), Frames(LANCET + "_lock", 13)));
            dir.Add(STAMPEDE, () => Animated(Gun(STAMPEDE, "MIDLINE", 720, 3, Sound.Heavy, null,
                firepower: 95, style: 52, reliability: 62, recoil: 20, ergonomics: 42, accuracy: 48, caliber: 12, repair: 45),
                60, Hold(STAMPEDE, 25), Frames(STAMPEDE + "_cycle", 3), Hold(STAMPEDE, 1), Frames(STAMPEDE + "_cycle", 3),
                Hold(STAMPEDE, 4), Frames(STAMPEDE + "_glint", 13)));
            dir.Add(BASTION, () => Animated(Gun(BASTION, "MIDLINE", 800, 3, Sound.Heavy, null,
                firepower: 80, style: 60, reliability: 78, recoil: 36, ergonomics: 44, accuracy: 66, caliber: 45, repair: 40),
                80, Hold(BASTION, 20), Frames(BASTION + "_pulse", 21)));
            // Less-lethal: firepower under every gun order's minimum, so they sell to display case buyers, not to gun orders.
            dir.Add(LL_PISTOL, () => Gun(LL_PISTOL, "MIDLINE", 100, 0, Sound.Pistol, null,
                firepower: 7, style: 30, reliability: 55, recoil: 60, ergonomics: 60, accuracy: 40, caliber: 10, repair: 80));
            dir.Add(RIOT_GUN, () => Gun(RIOT_GUN, "MIDLINE", 160, 0, Sound.Heavy, null,
                firepower: 8, style: 20, reliability: 50, recoil: 35, ergonomics: 30, accuracy: 30, caliber: 12, repair: 90));
        }

        /// <summary>Guns whose caliber changed (10mm before): Rebalance moves the saved ones.</summary>
        public static readonly Dictionary<string, int> CALIBER_2_0 = new Dictionary<string, int>
        {
            { SLUG_GUN, 12 }, { RIOT_GUN, 12 }, { HAND_CANNON, 45 },
        };

        private enum Sound { Pistol, Gun, Heavy }

        private static void NoSuppressor(GameSlotInventory barrel)
        {
            var accepts = barrel.mayInventoryAddItemFunc;
            barrel.mayInventoryAddItemFunc = (mod, inv) => !mod.IsTag(GunModHelper.MOD_SUPPRESSOR_TAG)
                && (accepts == null || accepts.InvokeAllReduce(mod, inv, InvokeFuncExtensions.BoolReduceOR));
        }

        /// <summary>Takes nothing; EnableUnderbarrelSlot stays for its remove callbacks (stats refresh when ReturnUnfit expels).</summary>
        private static void NoUnderbarrel(GameSlotInventory underbarrel)
        {
            underbarrel.mayInventoryAddItemFunc = (mod, inv) => false;
        }

        /// <summary>Takes nothing, as NoUnderbarrel.</summary>
        private static void NoMuzzle(GameSlotInventory barrel)
        {
            barrel.mayInventoryAddItemFunc = (mod, inv) => false;
        }

        // Animated rare guns (the game's SpriteAnimationHelper): Bastion, a pulse runs along its veins; Lancet, its sight
        // locks on; Stampede, the bolt cycles twice then a glint runs over the metal. The frame names are saved on each
        // gun: never rename or remove these Textures/Items PNGs.
        private static GameItem Animated(GameItem gun, int ms, params IEnumerable<string>[] parts)
        {
            if (gun == null) return null;
            SpriteAnimationHelper.InitSpriteAnimation(gun, parts.SelectMany(p => p).ToList(), ms);
            return gun;
        }

        private static IEnumerable<string> Hold(string name, int count) => Enumerable.Repeat(name, count);

        private static IEnumerable<string> Frames(string name, int count) => Enumerable.Range(0, count).Select(i => name + "_" + i);

        private static GameItem Gun(string id, string tier, long value, int contraband, Sound sound, string reloadSound,
            int firepower, int style, int reliability, int recoil, int ergonomics, int accuracy, int caliber, int repair)
        {
            // Only the slots this gun can use (GunModHelper.CreateGunModWindow always makes all eight).
            var panels = new List<MachineryPanel>();
            var slots = new List<GameSlotInventory>();
            GameSlotInventory Slot(bool has, string key)
            {
                if (!has) return null;
                var slot = new GameSlotInventory { slotPriorityFunc = (_, _, _) => 2 };
                var grid = new GridPixelElement(1, 1);
                grid.Attach(new MachineryIntake(slot), 0, 0, 0, 0);
                panels.Add(new MachineryPanel(LocHelper.GetLocalizedMechanic(key), grid, key));
                slots.Add(slot);
                return slot;
            }
            GameSlotInventory stock = Slot(Array.IndexOf(STOCK_GUNS, id) >= 0, "mech_gun_tag_stock");
            GameSlotInventory rail = Slot(!NO_RAIL.Contains(id), "mech_gun_tag_rail");
            GameSlotInventory magazine = Slot(Array.IndexOf(MAGAZINE_10, id) >= 0 || Array.IndexOf(CALIBER_22, id) >= 0, "mech_gun_tag_magazine");
            GameSlotInventory underbarrel = Slot(true, "mech_gun_tag_underbarrel");
            GameSlotInventory barrel = Slot(true, "mech_gun_tag_barrel");
            GameSlotInventory special1 = Slot(true, "mech_gun_tag_special1");
            GameSlotInventory special2 = Slot(true, "mech_gun_tag_special2");
            GameSlotInventory special3 = Slot(true, "mech_gun_tag_special3");
            PixelWindow window = MachineHelper.CreateMachineryWindow(true, panels.ToArray());
            ((MachineryPanelRow)window.childElement).SetColumns(Math.Min(5, panels.Count));

            GameItem item = ItemDirectory.CreateEmptyItem(id)
                .SetSpriteAndShapeFromMod(Gsx.MOD_ID, id)
                .SetContentWindow(window);
            item.name = Gsx.L(id + "_name");
            item.shortDescription = Gsx.L(id + "_desc");
            item.flavorText = Gsx.L(id + "_flavor");
            if (id == CARBINE) item.EnableTag(RAIL_TAG, skipValidate: true);
            item.EnableManufacturer(Maker(id));
            item.SetGameItemType("WEAPON");
            item.SetGameItemType("FIREARM");
            item.SetGameItemType(tier);
            item.SetValue(value);
            if (contraband > 0)
            {
                ContrabandHelper.InitContrabandItem(item, contraband);
            }

            switch (sound)
            {
                case Sound.Pistol: AudioHelper.InitPistol(item); break;
                case Sound.Gun: AudioHelper.InitGun(item); break;
                default: AudioHelper.InitHeavyGun(item); break;
            }

            GunHelper.InitGun(item, firepower, style, reliability, recoil, ergonomics, accuracy, caliber, repair);
            if (stock != null) GunModHelper.EnableStockSlot(stock);
            if (rail != null) GunModHelper.EnableRailSlot(rail);
            if (magazine != null) GunModHelper.EnableMagazineSlot(magazine, reloadSound);
            GunModHelper.EnableBarrelSlot(barrel);
            if (Array.IndexOf(REVOLVERS, id) >= 0) NoSuppressor(barrel);
            if (Array.IndexOf(NO_MUZZLE, id) >= 0) NoMuzzle(barrel);
            GunModHelper.EnableUnderbarrelSlot(underbarrel);
            if (Array.IndexOf(BUILT_IN_UNDERBARREL, id) >= 0) NoUnderbarrel(underbarrel);
            GunModHelper.EnableSpecialSlot(special1);
            GunModHelper.EnableSpecialSlot(special2);
            GunModHelper.EnableSpecialSlot(special3);
            foreach (GameSlotInventory slot in slots)
            {
                Overlays.InitGunSlot(slot);
            }
            if (LessLethal.IsLessLethal(id))
            {
                LessLethal.WireConversion(item, slots);
            }
            GunHelper.SetEquipmentCondition(item, ItemFeatureList.EquipmentCondition.Good);
            return item;
        }

        public static GameItem Make(string id, ItemFeatureList.EquipmentCondition condition)
        {
            GameItem gun = Gsx.Make(id);
            if (gun != null && gun.IsTag("ADV_GUN_TAG"))
            {
                GunHelper.SetEquipmentCondition(gun, condition);
            }
            return gun;
        }
    }
}

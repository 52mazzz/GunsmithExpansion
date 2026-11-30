using System.Collections.Generic;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>Sealed crates opened by double-click. Contents mix vanilla and mod items; odds are listed in the tooltip.</summary>
    internal static class Crates
    {
        public const string PARTS = "gsx_crate_parts";
        public const string AMMO = "gsx_crate_ammo";
        public const string WEAPON = "gsx_crate_weapon";
        public const string COLLECTOR = "gsx_crate_collector";

        // ---- loot tables (value, weight) --------------------------------

        private static readonly List<(string, int)> AmmoTable = new List<(string, int)>
        {
            (Ammo.AMMO_22_RELOAD, 30), (Ammo.AMMO_10_RELOAD, 30), (Ammo.AMMO_10_STEEL, 10),
            ("small_pistol_ammo", 10), ("heavy_pistol_ammo", 10),
            ("small_pistol_ammo_p", 4), ("heavy_pistol_ammo_p", 4), ("small_pistol_ammo_nl", 2),
        };

        private static readonly List<(string, int)> CommonModTable = new List<(string, int)>
        {
            (GunMods.HOLO_SIGHT, 10), (GunMods.MUZZLE_BRAKE, 10), (GunMods.ANGLED_GRIP, 10),
            (GunMods.TACTICAL_LIGHT, 10), (GunMods.POLISHED_SLIDE, 8), (GunMods.MAG_10_EXT, 8),
            (GunMods.FOLDING_STOCK, 6), (GunMods.MATCH_TRIGGER, 5), (GunMods.REINFORCED_FRAME, 5),
            (GunMods.SCOPE_2X, 4), (GunMods.HEAVY_SUPPRESSOR, 3), (GunMods.BAYONET, 3),
            ("rds", 6), ("laser", 5), ("compensator", 5), ("grip", 5), ("internal_springs", 4),
            ("trigger_group", 4), ("silencer", 3), (GunMods.OVERPRESSURE_KIT, 2), (GunMods.GOLD_INLAY, 1),
        };

        private static readonly List<(string, int)> RareModTable = new List<(string, int)>
        {
            (GunMods.SCOPE_2X, 10), (GunMods.HEAVY_SUPPRESSOR, 10),
            (GunMods.MATCH_TRIGGER, 10), (GunMods.REINFORCED_FRAME, 10), (GunMods.OVERPRESSURE_KIT, 8),
            (GunMods.GOLD_INLAY, 6), ("silencer2", 6), ("match_barrel", 6), ("internal_springs_improved", 6),
        };

        private static readonly List<(string, int)> WeaponTable = new List<(string, int)>
        {
            (Guns.POCKET_PISTOL, 16), (Guns.SLUG_GUN, 14), (Guns.SERVICE_10, 12), (Guns.COMPACT_SMG, 8),
            (Guns.HAND_CANNON, 6), (Guns.CARBINE, 4), (Guns.SNUB_REVOLVER, 5),
            (Guns.FIVE_SEVEN, 8),
            ("printed_gun", 12), ("handmade_pistol", 10), ("heavy_handmade_pistol", 8),
            ("glock_receiver", 6), ("revolver", 5), ("smg", 3), ("shotgun", 3),
        };

        private static readonly List<(string, int)> CollectorGunTable = new List<(string, int)>
        {
            (Guns.CARBINE, 30), (Guns.HAND_CANNON, 30), (Guns.COMPACT_SMG, 20), ("smg", 10), ("shotgun", 10),
        };

        private static readonly List<(Cond, int)> WeaponCondition = new List<(Cond, int)>
        {
            (Cond.Poor, 30), (Cond.Fair, 30), (Cond.Good, 25), (Cond.Excellent, 12), (Cond.New, 3),
        };

        // ---- registration -----------------------------------------------

        public static void RegisterItems(ModItemDirectory dir)
        {
            // Base values use the full loot tables; the parts crate filters them to the current Vex rank.
            dir.Add(PARTS, () => Crate(PARTS, 180, OpenParts));
            dir.Add(AMMO, () => Crate(AMMO, 105, OpenAmmo));
            dir.Add(WEAPON, () => Crate(WEAPON, 300, OpenWeapon));
            dir.Add(COLLECTOR, () => Crate(COLLECTOR, 1200, OpenCollector));
        }

        private static GameItem Crate(string id, long value, System.Func<List<GameItem>> roll)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            item.name = Gsx.L(id + "_name");
            item.shortDescription = Gsx.L(id + "_desc");
            item.flavorText = Gsx.L(id + "_flavor");
            item.SetValue(value);
            AudioHelper.InitSolidMetal(item);
            item.soundActivate = "OPEN_CASE_PLASTIC1";
            item.canActivateSlotItemFunc = (crate, _, _) => GeneralHelper.IsItemOwned(crate);
            item.mayActivateSlotItemFunc = (crate, _, _) => GeneralHelper.IsItemOwned(crate);
            item.onActivateSlotItemFunc = (crate, _, _) => Open(crate, roll);
            ContainerHelper.AddContainerTooltipTag(item);   // the game's "Double-Click To Open" line
            item.shortDescription += RareMaterials.CrateLine(id);
            return item;
        }

        /// <summary>A crate of another file (RareMaterials.PARCEL): same opening, room check and tooltip.</summary>
        internal static GameItem MakeCrate(string id, long value, System.Func<List<GameItem>> roll) => Crate(id, value, roll);

        // ---- opening ------------------------------------------------------
        // EmporiumTryAdd destroys what does not fit, so the contents are placed while the crate still exists;
        // if one item has no room everything is undone and the crate stays.

        private static void Open(GameItem crate, System.Func<List<GameItem>> roll)
        {
            List<GameItem> loot = roll();
            bool collector = crate.identifier == COLLECTOR;
            if (collector)
            {
                // Hide the result until the reel stops: room is checked now (placed, then undone, so a full store keeps the crate),
                // the contents are rebuilt and placed when the reel lands or is closed.
                var ids = new List<string>();
                foreach (GameItem i in loot)
                {
                    if (i != null) ids.Add(i.identifier);
                }
                if (PlaceAll(loot, true))
                {
                    var won = new List<GameItem>();
                    foreach (string id in ids) won.Add(Guns.Make(id, Cond.New));
                    string odds = OddsLine();   // this crate's odds, before the Malorian count moves them
                    DevForcedNext = null;
                    CountMalorian(won);
                    crate.Destroy();
                    bool placedNow = false;
                    CrateWheel.Show(won, CollectorReel(), odds, () =>
                    {
                        if (placedNow) return;
                        placedNow = true;
                        if (!PlaceAll(won)) Gsx.Log.Warning("Collector's crate: no room at the end of the reel, contents lost.");
                    });
                    return;
                }
            }
            else if (PlaceAll(loot))
            {
                RareMaterials.OnCrateOpened(crate.identifier);
                crate.Destroy();
                return;
            }
            Gsx.Log.Log("Crate " + crate.identifier + " kept: not enough room for its contents.");
            GenericConfirmationUIManager ui = GenericConfirmationUIManager.Instance;
            if (ui != null)
            {
                ui.OpenPanelSingleButton(Gsx.L("crate_no_room"), LocHelper.GetLocalizedMainMenu("confirm"), () => ui.ClosePanel());
            }
        }

        /// <summary>Like GraphUtils.EmporiumTryAdd but nothing is destroyed: returns false, after undoing every placement, if an item fits nowhere.</summary>
        private static bool PlaceAll(List<GameItem> loot, bool dryRun = false)
        {
            EmporiumEntry e = EmporiumEntry.Instance;
            if (e == null)
            {
                DestroyAll(loot);
                return false;
            }
            // Away from the store (Vex's included) the loot goes where the player is: pockets, bag, ground (afterhourWindow).
            // The game's order starts with the main storage, which is off screen there. Never the front counter: the game
            // empties it every night, the player's items included (PlayerStore.EndNight -> EmporiumEntry.ClearFrontInv).
            bool outside = MapUIManager.Instance != null && MapUIManager.Instance.isOutside;
            var nodes = new List<GraphNodeStorage>();
            if (outside) nodes.Add(e.afterhourWindow);
            nodes.Add(e.invElement);
            nodes.Add(e.backInvinvElement);
            nodes.Add(e.showcaseElement);

            var counts = new Dictionary<GameItem, int>();
            foreach (GameInventory inv in new GameInventory[] { e.invElement, e.afterhourInventory, e.backInvinvElement, e.showcaseElement, e.frontInvinvElement })
            {
                if (inv?.childItems == null) continue;
                foreach (GameItem i in inv.childItems)
                {
                    if (i != null && !counts.ContainsKey(i)) counts[i] = i.unitCount;
                }
            }
            if (outside && e.afterhourWindow != null)   // pockets and the bag's contents too
            {
                foreach (GameItem i in GraphUtils.FindAllChildrenType<GameItem>(e.afterhourWindow))
                {
                    if (i != null && !counts.ContainsKey(i)) counts[i] = i.unitCount;
                }
            }

            foreach (GameItem item in loot)
            {
                if (item == null) continue;
                bool placed = false;
                foreach (GraphNodeStorage node in nodes)
                {
                    if (node == null || !GraphUtils.CanAccept(node, item)) continue;
                    if (GraphUtils.TryAcceptAll(node, item) == 0)
                    {
                        placed = true;
                        break;
                    }
                }
                if (!placed)
                {
                    Undo();
                    return false;
                }
            }
            if (dryRun)   // only a room check: take everything back out, the caller rebuilds the contents
            {
                Undo();
                return true;
            }
            // An item fully merged into a stack is left empty and unplaced: the game destroys those too.
            foreach (GameItem item in loot)
            {
                if (item != null && item.parentInventory == null) item.Destroy();
            }
            return true;

            void Undo()
            {
                DestroyAll(loot);
                foreach (KeyValuePair<GameItem, int> c in counts)
                {
                    if (c.Key.unitCount != c.Value) c.Key.SetUnitCount(c.Value);
                }
            }
        }

        private static void DestroyAll(List<GameItem> loot)
        {
            foreach (GameItem item in loot)
            {
                item?.Destroy();
            }
        }

        private static List<GameItem> OpenAmmo()
        {
            var loot = new List<GameItem>();
            int count = RNG.GetRandomInt(4, 6);
            for (int i = 0; i < count; i++)
            {
                loot.Add(Gsx.Make(Gsx.Pick(AmmoTable)));
            }
            return loot;
        }

        private static List<GameItem> OpenParts()
        {
            int tier = Progression.Tier;
            List<(string, int)> common = AvailableParts(CommonModTable, tier);
            var loot = new List<GameItem>
            {
                Gsx.Make(Gsx.Pick(common)),
                Gsx.Make(Gsx.Pick(common)),
            };
            List<(string, int)> rare = AvailableParts(RareModTable, tier);
            if (rare.Count > 0 && RNG.Roll(15))
            {
                loot.Add(Gsx.Make(Gsx.Pick(rare)));
            }
            return loot;
        }

        private static List<(string, int)> AvailableParts(List<(string, int)> table, int tier) =>
            table.FindAll(entry => LootRank(entry.Item1) <= tier);

        private static int LootRank(string id)
        {
            switch (id)
            {
                case "internal_springs":
                case "trigger_group":
                    return 1;
                case "compensator":
                case "silencer2":
                case "match_barrel":
                case "internal_springs_improved":
                    return 2;
                case "grip":
                    return 3;
                default:
                    return Workshop.AttachmentRank(id);
            }
        }

        private static List<GameItem> OpenWeapon()
        {
            if (RNG.Roll(2))
            {
                return new List<GameItem> { Guns.Make(Guns.GILDED_PISTOL, Gsx.Pick(WeaponCondition)) };
            }
            GameItem syndicate = ProbablyNuclear.RollSyndicateCrate();
            if (syndicate != null) return new List<GameItem> { syndicate };
            var loot = new List<GameItem> { Guns.Make(Gsx.Pick(ProbablyNuclear.WithSyndicateGuns(WeaponTable)), Gsx.Pick(WeaponCondition)) };
            if (RNG.Roll(25))
            {
                loot.Add(Gsx.Make(Gsx.Pick(AmmoTable)));
            }
            RareMaterials.CrateBonus(loot, WEAPON);
            return loot;
        }

        // ---- Malorian: the odds climb after each collector's crate without it (like the game's gun buyers),
        // counted only once the crate has opened (a refused opening rolls nothing).

        public const int MALORIAN_BASE = 5;
        private const string KEY_MALORIAN_MISSES = "malorian_misses";

        public static int MalorianMisses => ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_MALORIAN_MISSES, 0);

        /// <summary>Current chance (%) of a Malorian in the next collector's crate: 5 + 1 per crate without it.</summary>
        public static int MalorianChance => System.Math.Min(100, MALORIAN_BASE + MalorianMisses);

        private static void CountMalorian(List<GameItem> loot)
        {
            bool got = loot.Exists(i => i != null && i.identifier == Guns.MALORIAN);
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_MALORIAN_MISSES, got ? 0 : MalorianMisses + 1);
            Gsx.Log.Log("Collector's crate: " + (got ? "Malorian found, odds reset to " + MALORIAN_BASE + "%." : "no Malorian, next odds " + MalorianChance + "%."));
        }

        /// <summary>What goes by on the collector's reel (CrateWheel): crate guns about as often as held, Malorian and Crucible ~5% each.</summary>
        private static List<(string, int)> CollectorReel()
        {
            var reel = new List<(string, int)>(CollectorGunTable);
            reel.Add((Guns.GILDED_PISTOL, 15));
            reel.Add((Guns.MALORIAN, 6));
            reel.Add((Crucible.ID, 6));
            return reel;
        }

        public const int GILDED_CHANCE = 15;

        /// <summary>Real odds (%) of the next collector's crate, in the order OpenCollector rolls them.</summary>
        public static (double malorian, double crucible, double gilded) CollectorOdds()
        {
            double m = MalorianChance / 100.0, c = (1 - m) * Crucible.CHANCE / 100.0;
            return (100 * m, 100 * c, 100 * (1 - m - c) * GILDED_CHANCE / 100.0);
        }

        /// <summary>"4.8" / "4,8" (decimal comma in fr, es, ru), whole numbers without decimals.</summary>
        public static string Pct(double p)
        {
            string s = System.Math.Round(p, 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            string loc = LocHelper.GetCurrentLocaleCode() ?? "";
            return loc.StartsWith("fr") || loc.StartsWith("es") || loc.StartsWith("ru") ? s.Replace('.', ',') : s;
        }

        /// <summary>Rare weapons of the next crate: Malorian (climbing), gilded pistol, and the Crucible shown as "???".</summary>
        public static string OddsLine()
        {
            (double m, double c, double g) = CollectorOdds();
            return Gsx.L("crate_collector_odds", Pct(m), Pct(g), Pct(c));
        }

        internal static bool IsCrate(string id) => id == PARTS || id == AMMO || id == WEAPON || id == COLLECTOR;

        public static void Register() => ModHook.OnCreateTooltipLate += AddOddsLine;
        public static void Unregister() => ModHook.OnCreateTooltipLate -= AddOddsLine;

        private static void AddOddsLine(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item == null || item.identifier != COLLECTOR) return;
            builder.AddLine(OddsLine(), color: RenderHandler.ColorPalette.LightOrange);
        }

        /// <summary>Dev test (DevMenu): forces the next collector's crate weapon; null = normal roll. Not saved, cleared when a crate opens.</summary>
        internal static string DevForcedNext;

        private static List<GameItem> OpenCollector()
        {
            string forced = DevForcedNext;
            if (forced == Crucible.ID) return new List<GameItem> { Gsx.Make(Crucible.ID) };
            bool malorian = forced != null ? forced == Guns.MALORIAN : RNG.Roll(MalorianChance);
            if (forced == null && !malorian && RNG.Roll(Crucible.CHANCE))   // the Crucible alone
            {
                return new List<GameItem> { Gsx.Make(Crucible.ID) };
            }
            string gun = forced ?? (malorian ? Guns.MALORIAN : RNG.Roll(GILDED_CHANCE) ? Guns.GILDED_PISTOL : Gsx.Pick(CollectorGunTable));
            int tier = Progression.Tier;
            List<(string, int)> parts = AvailableParts(RareModTable, tier);
            if (parts.Count == 0) parts = AvailableParts(CommonModTable, tier);
            return new List<GameItem>
            {
                Guns.Make(gun, Cond.New),
                Gsx.Make(Gsx.Pick(parts)),
                Gsx.Make(Gsx.Pick(parts)),
            };
        }
    }
}

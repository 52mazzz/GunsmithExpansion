using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>The "Clandestine Gunsmith" start and six starting perks. The game only records which perks were
    /// picked; their effects live here (and in NightShop.PriceOf for the two price perks).</summary>
    internal static class Perks
    {
        public const string SCENARIO = Gsx.MOD_ID + ".clandestine_gunsmith";

        public const string CONTACTS = Gsx.MOD_ID + ".black_market_contacts";  // +2: shop -20%
        public const string HOARDER = Gsx.MOD_ID + ".ammo_hoarder";            // +1: 2 ammo crates
        public const string LOYAL = Gsx.MOD_ID + ".loyal_customer";            // +1: order book starts at 20 points
        public const int LOYAL_ORDER_POINTS = 20;
        public const string SUPPLIER = Gsx.MOD_ID + ".generous_supplier";      // +2: free parts crate, SUPPLIER_CHANCE % a night
        public const string FLAGGED = Gsx.MOD_ID + ".flagged";                 // -1: shop +25%
        public const string RACKET = Gsx.MOD_ID + ".protection_racket";        // -2: RACKET_FEE every RACKET_DAYS nights
        // Same scale as the game's money perks: Saving +1 = 150 once, Bad Lease -1 = rent +40 a week, Blackmail -2 =
        // 40 + day a week.
        public const int SUPPLIER_CHANCE = 10, RACKET_FEE = 80, RACKET_DAYS = 7;
        /// <summary>Wild network row "Parts Supplier" I-III: each level adds SUPPLIER_CHANCE % a night, on top of the perk.
        /// A crate is worth about 180, so a level brings about 18 a day: levels pay back in about 22, 33 and 44 days.</summary>
        public static readonly int[] SUPPLY_COST = { 0, 400, 600, 800 };

        public static string SupplyId(int n) => "GSX_SUPPLY_" + n;

        /// <summary>Called with Vex's contracts (Progression.RegisterContracts): AddNetworkUpgrade needs a game.</summary>
        internal static void RegisterSupply()
        {
            for (int n = 1; n <= 3; n++)
            {
                ModHelper.AddNetworkUpgrade(Gsx.MOD_ID, SupplyId(n), SUPPLY_COST[n], "Gunsmith",
                    title: Gsx.Localized("supply_" + n + "_title"),
                    description: () => Gsx.L("supply_desc", SUPPLIER_CHANCE),
                    onUnlock: null,
                    iconKey: Gsx.Sprite("gsx_net_supply_" + n),
                    prerequisites: n <= 1 ? new string[0] : new[] { SupplyId(n - 1) },
                    alreadyBought: Gsx.Localized("supply_bought"));
            }
        }

        public static int SupplyLevel()
        {
            int level = 0;
            while (level < 3 && ModHelper.IsNetworkUpgradeUnlocked(SupplyId(level + 1))) level++;
            return level;
        }

        public static int SupplierChance =>
            (ModHelper.IsStartingPerkActive(SUPPLIER) ? SUPPLIER_CHANCE : 0)
            + SUPPLIER_CHANCE * SupplyLevel()
            ;

        public static void Register()
        {
            ModHelper.AddStartingScenario(Gsx.MOD_ID, SCENARIO,
                title: Gsx.Localized("scenario_title"),
                description: Gsx.Localized("scenario_desc"),
                startWith: new[]
                {
                    Gsx.Localized("scenario_with_1"), Gsx.Localized("scenario_with_2"), Gsx.Localized("scenario_with_3"),
                    Gsx.Localized("scenario_with_4"), Gsx.Localized("scenario_with_5"),
                },
                onStart: StartScenario,
                iconKey: Gsx.Sprite("gsx_scenario_icon"),
                tag: Gsx.Localized("scenario_tag"),
                tagTone: StartingScenario.TagTone.Warning,
                skipIntro: true);

            Perk(CONTACTS, 2, StartingPerk.StartingPerkType.POSITIVE, "contacts", FLAGGED);
            Perk(HOARDER, 1, StartingPerk.StartingPerkType.POSITIVE, "ammo");
            Perk(LOYAL, 1, StartingPerk.StartingPerkType.POSITIVE, "loyal");
            Perk(SUPPLIER, 2, StartingPerk.StartingPerkType.POSITIVE, "gift");
            Perk(FLAGGED, -1, StartingPerk.StartingPerkType.NEGATIVE, "flagged", CONTACTS);
            Perk(RACKET, -2, StartingPerk.StartingPerkType.NEGATIVE, "racket");
        }

        public static void Unregister()
        {
            ModHelper.RemoveStartingScenarios(Gsx.MOD_ID);
            ModHelper.RemoveStartingPerks(Gsx.MOD_ID);
        }

        private static void Perk(string id, int cost, StartingPerk.StartingPerkType type, string icon, string incompatible = null)
        {
            string key = id.Substring(Gsx.MOD_ID.Length + 1);
            ModHelper.AddStartingPerk(Gsx.MOD_ID, id, cost, type,
                name: Gsx.Localized("perk_" + key + "_name"),
                description: Gsx.Localized("perk_" + key + "_desc"),
                iconKey: Gsx.Sprite("gsx_perk_" + icon),
                incompatiblePerks: incompatible != null ? new[] { incompatible } : null);
        }

        /// <summary>Vanilla Gunsmith start (-450 credits, rent +50, printer, Retired Gunsmith) without the gun permit:
        /// the run starts on the black market route (Progression) with Vex's contract I, Security -15, Black Market +20
        /// and a worn smuggler bay for the contraband guns. Buying the permits later makes the run legal.</summary>
        private static void StartScenario()
        {
            PlayerStore store = PlayerStore.Instance;
            ModHelper.AddCredit(-450, false);
            store.startingRent += 50;
            store.rentValue = store.startingRent;

            // One Viper and two conversion kits: the Viper chip comes later from Vex, the start prints legal Warden-10s.
            ModHelper.MoveItemToInventory(Guns.Make(Guns.POCKET_PISTOL, Cond.Fair));
            for (int i = 0; i < 2; i++) ModHelper.MoveItemToInventory(Gsx.Make(LessLethal.KIT));
            ToBackCounter(Gsx.Make("handmade_pistol_frame"));
            ToBackCounter(Gsx.Make("gun_part"));

            GiveStartPrinter();
            ToBackCounter(Gsx.Make(Printing.ChipId(Guns.LL_PISTOL)));
            for (int i = 0; i < 4; i++) ToBackCounter(Gsx.Make("printer_plastic"));

            foreach (string id in new[] { GunMods.HOLO_SIGHT, GunMods.MUZZLE_BRAKE, GunMods.ANGLED_GRIP, GunMods.POLISHED_SLIDE })
            {
                ToBackCounter(Gsx.Make(id));
            }
            for (int i = 0; i < 4; i++) ToBackCounter(Gsx.Make(Ammo.AMMO_22_RELOAD));
            for (int i = 0; i < 4; i++) ToBackCounter(Gsx.Make(Ammo.AMMO_10_RELOAD));
            ToBackCounter(Gsx.Make(Crates.PARTS));
            ToBackCounter(Gsx.Make("screwdriver"));
            ToBackCounter(Gsx.Make(Guide.ITEM_ID));
            // The firearm sign brings gun sellers (stock to buy), not buyers: those need a permit.
            ModHelper.MoveItemToDisplayCase(Gsx.Make("sign_firearm"));
            // A legal gun on show: the game's weapon visitors (ShowcaseHelper) come without a permit.
            GameItem warden = Guns.Make(Guns.LL_PISTOL, Cond.Fair);
            if (warden != null)
            {
                ModHelper.MoveItemToDisplayCase(warden);
                if (warden.parentInventory == null) Gsx.Give(warden);
            }
            // Like the vanilla Fence start: a worn 5x5 smuggler bay with the Viper, the kits and the 8 rounds. The 4x3 frame
            // never fits and stays out until assembled (low contraband: warning and -2 Security reputation, never seized).
            ModHelper.MoveItemToInventory(ItemFeatureHelper.SetShabby(Gsx.Make("smuggler_bay")));

            // The Retired Gunsmith (the game's source of printers and modules) comes weekly only with this upgrade.
            SetUpgradeUnlocked("RETIRED_GUNSMITH");
            StoreReputation.ModSecReputation(-15);
            // Raw: exactly the tier I threshold on every difficulty (the normal call scales it).
            StoreReputation.ModReputationRaw("FACTION_BLACK_MARKET", Progression.BLACK_MARKET_REP[1], false);

            Progression.GrantContracts(1);
            VexCats.GiveStartingCat();   // in the display case, like the vanilla Gunsmith start's permit
            VexIntro.MarkIntroduced();
        }

        /// <summary>The vanilla Gunsmith start's printer (battery 100, .22 chip, two stuck modules). The battery is
        /// re-checked once the printer is in the store: without it the printer cannot run on day 1.</summary>
        private static void GiveStartPrinter()
        {
            GameItem printer = PreBuiltItemHelper.CreateOldGunPrinter();
            GraphUtils.EmporiumTryAdd(EmporiumEntry.Instance.invElement, printer);
            if (printer.parentInventory == null) return;   // every store inventory full: the game logs it

            bool battery = printer.FindAllChildItems().Exists(c => c?.identifier != null && c.identifier.StartsWith("energy_credit"));
            if (!battery)
            {
                GameItem cell = PreBuiltItemHelper.EnergyCredit(100);
                GameSlotInventory slot = MachineHelper.GetBatterySlot(printer);
                if (slot != null) GraphUtils.TryAcceptAll(slot, cell);
                if (cell.parentInventory == null) GraphUtils.EmporiumTryAdd(EmporiumEntry.Instance.backInvinvElement, cell);
                Gsx.Log.Log("Start printer had no battery; one was added.");
            }
        }

        /// <summary>Back counter first, then the rest of the store. ModHelper.MoveItemToBackCounter silently drops what
        /// does not fit, and this start fills the 18x4 counter; GraphUtils.EmporiumTryAdd falls back to other inventories
        /// and logs what still does not fit.</summary>
        private static void ToBackCounter(GameItem item)
        {
            if (item == null) return;
            GraphUtils.EmporiumTryAdd(EmporiumEntry.Instance.backInvinvElement, item);
        }

        private static void SetUpgradeUnlocked(string id)
        {
            if (PlayerStore.Instance.networkUpgrade.TryGetValue(id, out NetworkUpgrade upgrade))
            {
                upgrade.state = 2;
            }
        }

        /// <summary>One-time perk effects at the start of a new run (any scenario).</summary>
        public static void OnNewGameStarted(string scenarioId)
        {
            if (ModHelper.IsStartingPerkActive(HOARDER))
            {
                ToBackCounter(Gsx.Make(Crates.AMMO));
                ToBackCounter(Gsx.Make(Crates.AMMO));
            }
            if (ModHelper.IsStartingPerkActive(LOYAL))
            {
                // Vex knows you: no store visit, and the order book starts at 20 points (-10%).
                Progression.AddOrderPoints(LOYAL_ORDER_POINTS);
                VexIntro.MarkIntroduced();
            }
        }

        /// <summary>Daily perk effects, at the end of each night. The game saves before the morning hooks and does not
        /// run them again when that save loads, so a morning gift would be lost on reload.</summary>
        public static void OnNightEnd()
        {
            if (SupplierChance > 0 && RNG.Roll(SupplierChance))
            {
                ToBackCounter(Gsx.Make(Crates.PARTS));
                Gsx.Log.Log("Parts supplier (" + SupplierChance + " %): a parts crate was left on the back counter.");
            }
            // The night of day 7, 14...: dayCounter is the day just ended (StoreStation.StartDay comes after this hook).
            if (ModHelper.IsStartingPerkActive(RACKET) && StoreStation.Instance != null && StoreStation.Instance.dayCounter % RACKET_DAYS == 0)
            {
                ModHelper.AddCredit(-RACKET_FEE);
            }
        }
    }
}

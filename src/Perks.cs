using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>The "Clandestine Gunsmith" start and six starting perks. The game only records which perks were
    /// picked; their effects live here (and in NightShop.PriceOf for the two price perks).</summary>
    internal static class Perks
    {
        public const string SCENARIO = Gsx.MOD_ID + ".clandestine_gunsmith";

        public const string CONTACTS = Gsx.MOD_ID + ".black_market_contacts";  // +1: shop -20%
        public const string HOARDER = Gsx.MOD_ID + ".ammo_hoarder";            // +1: 2 ammo crates
        public const string LOYAL = Gsx.MOD_ID + ".loyal_customer";            // +2: order book starts at 20 points
        public const int LOYAL_ORDER_POINTS = 20;
        public const string SUPPLIER = Gsx.MOD_ID + ".generous_supplier";      // +2: 20%/day free parts crate
        public const string FLAGGED = Gsx.MOD_ID + ".flagged";                 // -1: shop +25%
        public const string RACKET = Gsx.MOD_ID + ".protection_racket";        // -2: -40 credits each morning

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

            Perk(CONTACTS, 1, StartingPerk.StartingPerkType.POSITIVE, "contacts", FLAGGED);
            Perk(HOARDER, 1, StartingPerk.StartingPerkType.POSITIVE, "ammo");
            Perk(LOYAL, 2, StartingPerk.StartingPerkType.POSITIVE, "loyal");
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

            ModHelper.MoveItemToInventory(Guns.Make(Guns.POCKET_PISTOL, Cond.Poor));
            ModHelper.MoveItemToInventory(Guns.Make(Guns.POCKET_PISTOL, Cond.Fair));
            ToBackCounter(Gsx.Make("handmade_pistol_frame"));
            ToBackCounter(Gsx.Make("gun_part"));

            GiveStartPrinter();
            ToBackCounter(Gsx.Make(Printing.ChipId(Guns.POCKET_PISTOL)));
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
            // Like the vanilla Fence start: a worn 5x5 smuggler bay with the two Vipers and the 8 rounds. The 4x3 frame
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

        /// <summary>Daily perk effects, each morning.</summary>
        public static void OnWakingUp()
        {
            if (ModHelper.IsStartingPerkActive(SUPPLIER) && RNG.Roll(20))
            {
                ToBackCounter(Gsx.Make(Crates.PARTS));
                Gsx.Log.Log("Generous supplier: a parts crate was left on the back counter.");
            }
            if (ModHelper.IsStartingPerkActive(RACKET))
            {
                ModHelper.AddCredit(-40);
            }
        }
    }
}

using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>Test buttons in the game debug panel (F9), shown only when the developer tools are on (dev.txt next to the exe).</summary>
    internal static class DevMenu
    {
        private const string P = "Gunsmith: ";

        private static readonly string[] GUNS =
        {
            Guns.POCKET_PISTOL, Guns.SERVICE_10, Guns.HAND_CANNON, Guns.COMPACT_SMG,
            Guns.CARBINE, Guns.SLUG_GUN, Guns.GILDED_PISTOL, Guns.MALORIAN, Guns.SNUB_REVOLVER,
            Guns.FIVE_SEVEN,
        };

        private static readonly string[] MODS =
        {
            GunMods.HOLO_SIGHT, GunMods.SCOPE_2X, GunMods.MUZZLE_BRAKE, GunMods.HEAVY_SUPPRESSOR,
            GunMods.ANGLED_GRIP, GunMods.TACTICAL_LIGHT, GunMods.MAG_10_EXT,
            GunMods.FOLDING_STOCK, GunMods.POLISHED_SLIDE, GunMods.MATCH_TRIGGER, GunMods.GOLD_INLAY,
            GunMods.REINFORCED_FRAME, GunMods.OVERPRESSURE_KIT, GunMods.BAYONET,
        };

        private static readonly string[] AMMO = { Ammo.AMMO_22_RELOAD, Ammo.AMMO_10_RELOAD, Ammo.AMMO_10_STEEL, Ammo.AMMO_45, Ammo.AMMO_12 };
        private static readonly string[] CRATES = { Crates.PARTS, Crates.AMMO, Crates.WEAPON, Crates.COLLECTOR };

        public static void Register()
        {
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "all guns", () => Spawn("guns", GUNS));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "worn guns (repair)", SpawnWornGuns);
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "all attachments", () => Spawn("attachments", MODS));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "ammo", () => Spawn("ammo", AMMO, AMMO, AMMO, new[] { AmmoCase.ID, AmmoCase.LARGE_ID }));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "all crates", () => Spawn("crates", CRATES));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "less-lethal + kit + gun rack", () =>
                Spawn("less-lethal", LessLethal.GUNS, new[] { LessLethal.KIT, GunRack.ID }));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "3D printing kit", SpawnPrintingKit);
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "frames + gun parts", SpawnFrames);
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "refurbishing bench kit", SpawnBenchKit);
            // the next collector crate holds exactly this weapon, until a collector crate opens
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "next collector's crate = Crucible", () => ForceNext(Crucible.ID));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "next collector's crate = Malorian", () => ForceNext(Guns.MALORIAN));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "next collector's crate = gilded pistol", () => ForceNext(Guns.GILDED_PISTOL));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "next collector's crate = carbine", () => ForceNext(Guns.CARBINE));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "next collector's crate = hand cannon", () => ForceNext(Guns.HAND_CANNON));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "next collector's crate = compact SMG", () => ForceNext(Guns.COMPACT_SMG));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "next collector's crate = normal roll", () => ForceNext(null));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "Vex's lucky cats I-III", () =>
                Spawn("lucky cats", new[] { VexCats.CatId(1), VexCats.CatId(2), VexCats.CatId(3) }));

            // customers, next in line, in "Command" like the game's own "Queue ... Gun Order" buttons (AddNextClient)
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Command", P + "gun buyer (Lower Levels)", () =>
                Queue("Lower Levels gun buyer", StoreClientListGun.CreateLLGunBuyer()));
            for (int tier = 1; tier <= 3; tier++)
            {
                int t = tier;
                ModHelper.AddDebugFunction(Gsx.MOD_ID, "Command", P + "mod gun order, rank " + t, () =>
                    Queue("mod gun order, rank " + t, OrderBuyer(t, Workshop.CreateModOrder(t))));
                ModHelper.AddDebugFunction(Gsx.MOD_ID, "Command", P + "Vex's buyer, rank " + t, () =>
                    Queue("Vex's buyer, rank " + t, Progression.CreateShadyBuyer(t)));
            }
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Command", P + "concealed-carry order", () =>
                Queue("concealed-carry order", OrderBuyer(3, Workshop.ConcealedCarryOrder())));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Command", P + "Marco (sells FR1-ES)", () =>
                Queue("Marco", Fries.CreateSeller()));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "FR1-ES (talking gun)", () => Spawn("FR1-ES", new[] { Fries.ID }));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Command", P + "gun tinkerer", () =>
                Queue("gun tinkerer", Workshop.CreateTinkerer()));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Command", P + "commission: buyer who orders", () =>
                Queue("commission offer", Commission.CreateOffer(System.Math.Max(1, Commission.PickTier()))));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Command", P + "commission: buyer back now", () =>
                Queue("commission return", Commission.IsOpen ? Commission.CreateReturn(StoreStation.GetDayCounter()) : null));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + ".45 / 12 gauge rounds, presses, 10mm caliber kit", () =>
                Spawn("calibers", new[] { Ammo.AMMO_45, Ammo.AMMO_45, Ammo.AMMO_12, Ammo.AMMO_12, Workshop.PRESS_45, Workshop.PRESS_12,
                    Caliber.KIT, "handmade_pistol", Guns.COMPACT_SMG }));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Spawn", P + "autoloader kit + chip pouch + materials", () =>
                Spawn("autoloader", new[] { Autoloader.KIT_ID, ChipPouch.ID, "printer_plastic", "printer_plastic", "printer_plastic",
                    "metal_ingot", "metal_ingot", "gun_part" }));

            // station news Vex follows (StationNews): the game operation plus Vex event now instead of the next morning.
            // No crackdown: the game keeps the store door shut then; martial law triggers Vex's "Closed" instead.
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "weapon shipment (game: -35% weapons and ammo)", () =>
                StartNews(OperationListBM.IllegalWeaponShipment(), null));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "martial law + Vex closed", () =>
                StartNews(OperationListSec.MartialLaw(), StationNews.LOCKDOWN));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "gang war (buyer next morning, 50%)", () =>
                StartNews(OperationListBM.GangWar(), null));

            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "night: close the store now", CloseStoreNow);
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "night: go to Vex's armory now", GoToVex);
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "night: unlimited trips (on/off)", ToggleUnlimitedTrips);
            ModHook.OnReturningStoreEarly += RefillTrips;

            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "+5000 credits", () => ModHelper.AddCredit(5000));
            // Two routes: the cats only draw buyers for a tier without its permit, so one button giving both would defeat them.
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "Vex: unlock everything (black market: cats, no permit)", () => UnlockVex(false));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "Vex: unlock everything (gun permits)", () => UnlockVex(true));
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Store", P + "Vex: +10 order points", () =>
            {
                Progression.AddOrderPoints(10);
                Gsx.Log.Log("[dev] order points: " + Progression.OrderPoints + " (-" + Progression.Discount + "% at Vex)");
            });

            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Special", P + "item self-test", SelfTest);
            NeonDevMenu.Register();   // its own window, when Neon Undertow is enabled
        }

        public static void Unregister()
        {
            ModHelper.RemoveDebugFunctions(Gsx.MOD_ID);
            ModHook.OnReturningStoreEarly -= RefillTrips;
            NeonDevMenu.Unregister();
        }

        // ---- the night ---------------------------------------------------------

        private static bool unlimitedTrips;

        private static void Say(string text)
        {
            Gsx.Log.Log("[dev] " + text);
            StoreUIManager.Instance?.Notify(text);
        }

        /// <summary>Closes the store like the shutter button (StoreShutterButton.EndAndClose), even with an undismissable customer.</summary>
        private static void CloseStoreNow()
        {
            PlayerStore store = PlayerStore.Instance;
            if (store == null || StoreShutterButton.Instance == null) return;
            if (store.storeState == PlayerStore.StoreState.CLOSED) { Say("The store is already closed: it is night."); return; }
            if (store.storeState != PlayerStore.StoreState.OPEN) { Say("Open the shutter first (morning), then close it with this button."); return; }
            // Also dismisses customers the game refuses to send away (CanEndDay false), like its devMode shutter.
            bool important = !store.CanEndDay();
            StoreShutterButton.Instance.EndAndClose();
            if (important) Say("Store closed: it is night. A customer who cannot normally be sent away was sent away too.");
            else Say("Store closed: it is night. The door leads out (the game's own conditions: wounds, crackdown...).");
        }

        /// <summary>Travels to Vex's armory like the night map (MapUIManager.Travel), ignoring door conditions and trips left.</summary>
        private static void GoToVex()
        {
            PlayerStore store = PlayerStore.Instance;
            MapUIManager map = MapUIManager.Instance;
            if (store == null || map == null) return;
            if (store.storeState != PlayerStore.StoreState.CLOSED)
            {
                Say("Close the store first (\"night: close the store now\"), then press this again once the shutter is down.");
                return;
            }
            if (map.IsOutside) { Say("Already out: come back to the store first."); return; }
            AfterhourLocation vex = AfterhourLocation.Get(NightShop.LOCATION_ID);
            if (vex == null) { Say("Vex's armory is not registered."); return; }
            if (!vex.IsAvailable()) { Say("Vex's armory is closed tonight (event)."); return; }
            map.Travel(vex);
        }

        /// <summary>Grants an extra trip each return (PlayerStore.visitLeftTonight is normally 1 per night).</summary>
        private static void ToggleUnlimitedTrips()
        {
            unlimitedTrips = !unlimitedTrips;
            if (unlimitedTrips && PlayerStore.Instance != null && PlayerStore.Instance.storeState == PlayerStore.StoreState.CLOSED)
            {
                PlayerStore.Instance.visitLeftTonight = System.Math.Max(PlayerStore.Instance.visitLeftTonight, 1);
            }
            Say("Unlimited night trips: " + (unlimitedTrips ? "ON" : "OFF"));
        }

        private static void RefillTrips()
        {
            if (!unlimitedTrips || PlayerStore.Instance == null) return;
            if (PlayerStore.Instance.storeState == PlayerStore.StoreState.CLOSED)
                PlayerStore.Instance.visitLeftTonight = System.Math.Max(PlayerStore.Instance.visitLeftTonight, 1);
        }

        // ---- spawning ---------------------------------------------------------

        private static void ForceNext(string id)
        {
            Crates.DevForcedNext = id;
            Say(id == null ? "Next collector's crate: normal roll." : "Next collector's crate: " + id + " for sure.");
        }

        /// <summary>Creates the items and places them in the store; reports how many found a place.</summary>
        private static void Spawn(string what, params string[][] lists)
        {
            int made = 0, placed = 0;
            var missing = new List<string>();
            foreach (string[] ids in lists)
            {
                foreach (string id in ids)
                {
                    GameItem item = Gsx.Make(id);
                    if (item == null) { missing.Add(id); continue; }
                    made++;
                    Gsx.Give(item);
                    if (item != null && item.parentInventory != null) placed++;
                }
            }
            Report(what, made, placed, missing);
        }

        private static void Spawn(string what, string[] ids) => Spawn(what, new[] { ids });

        private static void SpawnWornGuns()
        {
            int placed = 0;
            foreach (string id in GUNS)
            {
                GameItem gun = Guns.Make(id, ItemFeatureList.EquipmentCondition.Poor);
                Gsx.Give(gun);
                if (gun != null && gun.parentInventory != null) placed++;
            }
            Report("worn guns", GUNS.Length, placed, null);
        }

        /// <summary>The vanilla printer with both modules, every chip of the mod and the materials for a few prints.</summary>
        private static void SpawnPrintingKit()
        {
            var ids = new List<string> { "printer", "printer_module_metal", "printer_module_cnc", "powerblock" };
            foreach (string gun in Guns.METAL_PRINTED) ids.Add(Printing.ChipId(gun));
            foreach (string gun in Guns.PLASTIC_PRINTED) ids.Add(Printing.ChipId(gun));
            ids.Add(Workshop.PRESS_22);
            ids.Add(Workshop.PRESS_10);
            ids.Add(Production.AMMO_BATCH);
            for (int i = 0; i < 8; i++) ids.Add("metal_ingot");
            for (int i = 0; i < 4; i++) ids.Add("scrap_metal");
            for (int i = 0; i < 6; i++) ids.Add("printer_plastic");
            for (int i = 0; i < 4; i++) ids.Add("gun_part");
            Spawn("3D printing kit", ids.ToArray());
        }

        /// <summary>Each printed carcass plus a gun part to finish it (drop the part on the carcass).</summary>
        private static void SpawnFrames()
        {
            var ids = new List<string>();
            foreach (string gun in Guns.METAL_PRINTED)
            {
                ids.Add(Printing.FrameId(gun));
                ids.Add("gun_part");
            }
            Spawn("frames", ids.ToArray());
        }

        /// <summary>Signs Vex's contracts and unlocks her stock via gun permits, or via the black market (cats + reputation 60).</summary>
        private static void UnlockVex(bool permits)
        {
            if (permits)
            {
                for (int n = 1; n <= 3; n++)
                {
                    if (Progression.HasPermit(n)) continue;
                    GameItem permit = Gsx.Make("permit_gun_" + n);
                    if (permit == null) continue;
                    PermitHelper.GrantedFromPermit(permit);
                    Gsx.Give(permit);
                }
            }
            else
            {
                int missing = Progression.BLACK_MARKET_REP[3] - Progression.BlackMarketRep;
                if (missing > 0) StoreReputation.ModReputationRaw("FACTION_BLACK_MARKET", missing, false);
            }
            VexIntro.MarkIntroduced();
            Progression.GrantContracts(3);
            if (!permits) VexCats.DevHoldAll();
            int withPermit = 0;
            for (int n = 1; n <= 3; n++) if (Progression.HasPermit(n)) withPermit++;
            Say("Vex unlocked: stock tier " + Progression.Tier + ", black market reputation " + Progression.BlackMarketRep
                + (permits ? ", gun permits I-III." : withPermit > 0
                    ? ", cats in the display case; " + withPermit + " tier(s) already have a gun permit: the cats draw nobody there."
                    : ", the 3 lucky cats in the display case (Clientele panel: Vex's buyers)."));
        }

        /// <summary>The bench, a full battery, a worn gun and the parts and ingot to bring it to New.</summary>
        private static void SpawnBenchKit()
        {
            var items = new List<GameItem> { Gsx.Make(Bench.ID), PreBuiltItemHelper.EnergyCredit(100),
                Guns.Make(Guns.SERVICE_10, ItemFeatureList.EquipmentCondition.Poor) };
            for (int i = 0; i < 9; i++) items.Add(Gsx.Make(i < 8 ? "gun_part" : "metal_ingot"));
            int placed = 0;
            foreach (GameItem item in items)
            {
                if (item == null) continue;
                Gsx.Give(item);
                if (item.parentInventory != null) placed++;
            }
            Report("bench kit", items.Count, placed, null);
        }

        // ---- customers and station news ----------------------------------------

        private static StoreClient OrderBuyer(int tier, GunOrderData order)
        {
            switch (tier)
            {
                case 1: return StoreClientListGun.CreateLLGunBuyer(order);
                case 2: return StoreClientListGun.CreateMercGunBuyer(order);
                default: return StoreClientListGun.CreateULBuyer(order);
            }
        }

        private static void Queue(string what, StoreClient client)
        {
            if (PlayerStore.Instance?.storeClientManager == null || client == null) return;
            PlayerStore.Instance.storeClientManager.AddNextClient(client);
            Gsx.Log.Log("[dev] next customer: " + what);
        }

        private static void StartNews(StoreEvent operation, string vexEvent)
        {
            if (StoreStation.Instance?.storeEventManager == null || operation == null) return;
            StoreStation.Instance.storeEventManager.ActivateEvent(operation, false, true);
            string msg = "[dev] station news: " + operation.identifier + " active for " + operation.duration + " days";
            if (vexEvent != null)
            {
                // Vex's armory holds one event at a time (NightShop): the current one ends first
                foreach (AfterhourEventDefinition active in AfterhourEvents.GetActive(NightShop.LOCATION_ID))
                    ModHelper.EndAfterhourEvent(active.id);
                msg += "; Vex's event " + (ModHelper.StartAfterhourEvent(vexEvent) ? "started" : "NOT started (armory not discovered yet?)");
            }
            Gsx.Log.Log(msg);
        }

        // ---- checks -----------------------------------------------------------

        /// <summary>Creates every item of the mod once and logs the ones that fail.</summary>
        private static void SelfTest()
        {
            var ids = new List<string>();
            ids.AddRange(GUNS);
            ids.AddRange(MODS);
            ids.AddRange(AMMO);
            ids.AddRange(CRATES);
            foreach (string gun in Guns.METAL_PRINTED) { ids.Add(Printing.FrameId(gun)); ids.Add(Printing.ChipId(gun)); }
            foreach (string gun in Guns.PLASTIC_PRINTED) ids.Add(Printing.ChipId(gun));
            ids.Add(Bench.ID);
            ids.Add(AmmoCase.ID);
            ids.Add(AmmoCase.LARGE_ID);
            ids.Add(Workshop.PRESS_22);
            ids.Add(Workshop.PRESS_10);
            ids.Add(Workshop.PRESS_45);
            ids.Add(Workshop.PRESS_12);
            ids.Add(Production.AMMO_BATCH);
            ids.Add(Caliber.KIT);
            ids.Add(Commission.SLIP_ID);
            ids.Add(Autoloader.KIT_ID);
            ids.AddRange(LessLethal.GUNS);
            ids.Add(LessLethal.KIT);
            ids.Add(GunRack.ID);

            var bad = new List<string>();
            foreach (string id in ids)
            {
                try
                {
                    GameItem item = Gsx.Make(id);
                    if (item == null) { bad.Add(id + " (null)"); continue; }
                    if (string.IsNullOrEmpty(item.name) || item.name.StartsWith("gsx_")) bad.Add(id + " (no name)");
                    GraphUtils.DestroyIfUnplaced(item, "Gunsmith self-test");
                }
                catch (System.Exception e)
                {
                    bad.Add(id + " (" + e.GetType().Name + ": " + e.Message + ")");
                }
            }
            Gsx.Log.Log("[dev] sprites rebuilt from the game's own: " + (SpriteRecipes.AllBuilt ? "all" : "incomplete, see above"));
            Gsx.Log.Log("[dev] self-test: " + (ids.Count - bad.Count) + "/" + ids.Count + " items OK"
                        + (bad.Count > 0 ? "; failed: " + string.Join(", ", bad) : ""));
        }

        internal static void Report(string what, int made, int placed, List<string> missing)
        {
            string msg = "[dev] " + what + ": " + placed + "/" + made + " placed";
            if (placed < made) msg += " (the store is full: free some space)";
            if (missing != null && missing.Count > 0) msg += "; unknown ids: " + string.Join(", ", missing);
            Gsx.Log.Log(msg);
            // The game destroys what does not fit (GraphUtils.EmporiumTryAdd), so say it on screen too.
            GenericConfirmationUIManager ui = GenericConfirmationUIManager.Instance;
            if (placed < made && ui != null)
            {
                ui.OpenPanelSingleButton("Gunsmith: " + (made - placed) + " of " + made + " " + what + " did not fit and were not spawned. Free some space in the store.",
                    LocHelper.GetLocalizedMainMenu("confirm"), () => ui.ClosePanel());
            }
        }
    }
}

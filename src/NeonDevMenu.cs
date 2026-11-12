using System;
using System.Collections.Generic;
using TMPro;

namespace GunsmithExpansion
{
    /// <summary>Gunsmith side of the links with Neon Undertow, by mod id only: boarding order and Vex's Brinewake line.</summary>
    internal static class NeonLink
    {
        public static bool Enabled => ModLoader.IsModEnabled(NeonDevMenu.NEON_ID);

        /// <summary>% of Vex's armory visits where she mentions Brinewake's boarding crews.</summary>
        public const int VEX_LINE_CHANCE = 35;

        public static bool ForceVexLine;
    }

    /// <summary>Panel for testing both mods together (F9 debug panel, "Special" column). Registered only when Neon Undertow is enabled.
    /// Neon's DLL is never referenced: its back-room services are network upgrades, and NetworkUpgrade.Unlock() runs its own code without the day and price gates.
    /// </summary>
    internal static class NeonDevMenu
    {
        public const string NEON_ID = "water_seller_english_collection";
        private const string WINDOW = "gsx_neon_dev_panel";
        private const string GAME_PANEL = "debug_panel";
        private const string ROOM = "neon_room_";
        private const float COL = 190f;   // the game's debug panel sizes (CustomUIDebugPanel)

        // Neon's fit card for the bench exists only when Neon sees Gunsmith enabled. Bay 1 is index 0.
        private const string BENCH_FIT_CARD = ROOM + "fit_0_gunsmith_" + Bench.ID;

        // Neon's recipe books (NeonContent.Prefix + id); a missing id (other Neon version) shows in the spawn report.
        private const string NEON = "neon_undertow_";
        private static readonly string[] KITCHEN_BOOKS =
            { NEON + "kitchen_book_1", NEON + "kitchen_book_2", NEON + "kitchen_book_3", NEON + "kitchen_book_4", NEON + "kitchen_book_5" };
        private static readonly string[] RECIPE_BOOKS =
        {
            NEON + "kitchen_book_1", NEON + "kitchen_book_2", NEON + "kitchen_book_3", NEON + "kitchen_book_4", NEON + "kitchen_book_5",
            NEON + "soda_handbook", NEON + "galley_handbook", NEON + "workshop_handbook", NEON + "production_handbook",
            NEON + "brew_handbook", NEON + "bar_handbook", NEON + "handbook",
        };

        // Neon's customers used by the links (its StoreClientListDict entries; NeonFactions.BoardingCrew, Bounties.Widow).
        private static readonly string[] BOARDING_CREW =
            { "neon_customer_rhea_cinder", "neon_customer_kestrel_marr", "neon_customer_tarek_vale" };
        private const string DAHLIA = "neon_wanted_dahlia_vey";
        private static int nextCrew;

        private struct Button
        {
            public string name, tip;
            public Action action;
            public bool tall;
        }

        public static void Register()
        {
            if (!ModLoader.IsModEnabled(NEON_ID)) return;
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Special", "Neon Undertow Panel", Open, tall: true);
        }

        public static void Unregister()
        {
            CustomUIWindow window = CustomUIManager.Instance?.GetWindow(WINDOW);
            if (window != null && window.IsAlive) window.Close();
        }

        private static List<(string title, Button[] buttons)> Columns() => new List<(string, Button[])>
        {
            ("Neon: state", new[]
            {
                B("Neon status", Status, "Neon's version and where it loads from, the day, its back-room services (bays, racks) and whether it saw Gunsmith (bench fit cards). Also in Player.log.", tall: true),
                B("Neon save data -> log", DumpModData, "Every key Neon keeps in the save (ModHelper.GetModData), written to Player.log. The back room is only written when the game saves."),
                B("Wild's network", ModHelper.OpenWildNetwork, "Neon's back-room services are on the network's Back room tab: bays, racks, fitting and dismantling."),
                B("+5000 credits", () => ModHelper.AddCredit(5000), "For the fitting cards (Neon's install costs)."),
                B("Back to Debug Panel", BackToGamePanel),
            }),
            ("Neon: back room", new[]
            {
                B("Unlock bays 2-4", () => UnlockRoom("bays", ROOM + "bay_2", ROOM + "bay_3", ROOM + "bay_4"),
                    "Runs Neon's own unlock for each bay, without its day (3 / 7 / 14) and price (400 / 900 / 1800) gates. At the shop, after the back room has loaded."),
                B("Racks I-III + greenery", () => UnlockRoom("racks", ROOM + "rack_1", ROOM + "rack_2", ROOM + "rack_3", ROOM + "plant")),
                B("Gunsmith bay: printer + bench", SpawnGunsmithBay,
                    "The two machines Neon's gunsmith bay takes (vanilla printer, refurbishing bench), a full battery and a worn gun for the bench. Fit them from Wild's network, Back room tab.", tall: true),
                B("Other bays: fridge, galley, canner", () => Spawn("Neon bay machines", "fridge", "neon_undertow_galley", "neon_undertow_soda_crafter"),
                    "One machine of each other kind Neon fits in a bay."),
            }),
            ("GE x Neon: links", new[]
            {
                B("Links status", LinkStatus,
                    "Which links this pair of builds has: Brinewake arms buyers (L1), Vex's Brinewake line (L3), gunsmith bay (L2), Dahlia Vey's keepsake gun (L4), Brinewake boarding order (L5). Also in Player.log.", tall: true),
                B("Brinewake arms buyer next", BrinewakeBuyer,
                    "Next customer: one of Brinewake's boarding crew (Rhea Cinder, Kestrel Marr, Tarek Vale in turn). They buy guns, melee weapons and ammo (contraband: weapon trafficking), and name Vex when Gunsmith is on.", tall: true),
                B("Guns, blade, ammo to sell", SpawnSellables,
                    "A Sentinelle 10 and an Escopette (good), the game's handmade pistol and combat machete, ammo (.22 and 10mm, game and reloaded)."),
                B("Dahlia Vey next", () => QueueNeon("Dahlia Vey", DAHLIA),
                    "Next customer: Neon's widow (bounty). With Gunsmith on she lays out a worn Vipère, Sentinelle or Escopette next to her knives, at her doubled keepsake price. Nothing if she was captured or reported."),
                B("Brinewake boarding order next", () => Queue("Brinewake boarding order", StoreClientListGun.CreateMercGunBuyer(Workshop.BoardingOrder())),
                    "Rank 2 gun buyer with the Brinewake boarding order (fewer than 14 cells, firepower > 30, reliability > 40). A Sentinelle 10 in good condition passes."),
                B("Vex: Brinewake line next visit", () => { NeonLink.ForceVexLine = true; Gsx.Log.Log("[dev] Vex will mention Brinewake on her next armory visit"); },
                    "Her next armory visit includes the Brinewake line for sure (otherwise " + NeonLink.VEX_LINE_CHANCE + "% of visits)."),
                B("Salvage kit (L6)", SpawnSalvageKit,
                    "A screwdriver and loose attachments (red-dot sight, laser, barrel, advanced suppressor, .22 magazine, stock). Use the screwdriver on each: gun parts, electronics or scrap back (about 55% of the value).", tall: true),
                B("Security inspection next", () => Queue("Security inspection", StoreClientList.CreateInspectionClient()),
                    "Next customer: a Security inspector. With a gun inside the gunsmith bay's printer or bench, Neon's search should find it (its bay is searched like the shop).", tall: true),
            }),
            ("Neon: books", new[]
            {
                B("Recipe books (all 12)", () => Spawn("Neon recipe books", RECIPE_BOOKS),
                    "Neon's 5 Megablock Kitchen books, Fizzworks canner, Galley, Workshop and Production handbooks, Cellar, Bar notebook and bottling handbook. "
                    + "Put one in the INPUT of the canner, galley or kitchen worktop to see its recipes.", tall: true),
                B("Kitchen books 1-5", () => Spawn("Neon kitchen books", KITCHEN_BOOKS)),
                B("Canner + production books", () => Spawn("Neon production books",
                    NEON + "soda_handbook", NEON + "galley_handbook", NEON + "workshop_handbook", NEON + "production_handbook"),
                    "The books the soda canner (Fizzworks) and the galley read their recipes from, put in their INPUT."),
                B("Book cubby (4 guides)", () => Spawn("Neon book cubby", NEON + "book_cubby"),
                    "Neon's starter cubby with its four guide volumes."),
                B("Recipe tests (Modding Panel)", OpenModdingPanel,
                    "Opens the game's Modding debug panel, where Neon registers its recipe tests (NeonRecipeTest: all recipes, cooking, canner + galley, recipe books). "
                    + "Neon only adds them when it runs from a local copy (Mods/NeonUndertow_dev), not the Workshop one.", tall: true),
            }),
        };

        private static Button B(string name, Action action, string tip = null, bool tall = false) =>
            new Button { name = name, action = action, tip = tip, tall = tall };

        // ---- the window (built like the game's own sub-panels, CustomUIDebugPanel) ----------

        private static void Open()
        {
            CustomUIManager ui = CustomUIManager.Instance;
            if (ui == null) return;
            ui.GetWindow(GAME_PANEL)?.Hide();
            CustomUIWindow old = ui.GetWindow(WINDOW);
            if (old != null && old.IsAlive) { old.Show(); return; }

            var columns = Columns();
            CustomUIBuilder b = ui.CreateWindow(WINDOW, "Neon Undertow (Gunsmith dev)", "rear")
                .SetSize(columns.Count * COL + (columns.Count - 1) * 4f + 16f, 552f)
                .SetDraggable(true)
                .SetCloseOnEscape();
            b.BeginRow();
            foreach (var column in columns)
            {
                b.BeginColumn();
                b.AddLabel("<b>" + column.title + "</b>");
                b.Last?.SetPreferredSize(COL, 20f);
                if (b.Last?.text != null) b.Last.text.alignment = TextAlignmentOptions.Center;
                b.BeginScroll(480f);
                CustomUIDebugPanel.ConfigureColumnScroll(b.CurrentContainer, COL, 2f);
                foreach (Button button in column.buttons)
                {
                    Button captured = button;
                    b.AddButton(button.name, () => Run(captured));
                    Style(b.Last, button.tall);
                    if (button.tip != null) b.WithTooltip(button.tip);
                }
                b.End();
                b.End();
            }
            b.End();
            b.Center();
            CustomUIWindow window = b.Show();
            CustomUIDebugPanel.SetBackgroundAlpha(window, 0.8f);
            CustomUIDebugPanel.ForwardDragsToWindow(window);
        }

        private static void Style(CustomUIElement element, bool tall)
        {
            if (element == null) return;
            element.SetPreferredSize(COL, tall ? 60f : 30f);
            if (element.text == null) return;
            element.text.alignment = TextAlignmentOptions.Center;
            element.text.enableWordWrapping = tall;
            element.text.fontSizeMax = element.text.fontSize;
            element.text.fontSizeMin = 9f;
            element.text.enableAutoSizing = true;
        }

        private static void Run(Button button)
        {
            try { button.action(); }
            catch (Exception e) { Gsx.Log.Warning("[dev] Neon panel, " + button.name + ": " + e); }
        }

        // Neon's tests live in the game's Modding panel and cannot be called directly, so this opens that panel.
        private static void OpenModdingPanel()
        {
            CustomUIManager.Instance?.GetWindow(WINDOW)?.Hide();
            CustomUIDebugPanel.OpenModdingPanel();
        }

        private static void BackToGamePanel()
        {
            CustomUIManager ui = CustomUIManager.Instance;
            if (ui == null) return;
            ui.GetWindow(WINDOW)?.Hide();
            CustomUIWindow panel = ui.GetWindow(GAME_PANEL);
            if (panel != null && panel.IsAlive) panel.Show();
            else CustomUIDebugPanel.Open();
        }

        // ---- state ------------------------------------------------------------------------

        private static void Status()
        {
            var lines = new List<string>();
            LoadedMod neon = ModLoader.Mods.Find(m => m.Manifest != null && m.Manifest.ID == NEON_ID);
            if (neon == null) lines.Add("Neon Undertow: not found in the mod list");
            else
            {
                lines.Add("Neon Undertow " + neon.Manifest.ModVersion + " (" + (neon.Source == ModSource.Local ? "local copy" : "Workshop")
                          + ", " + (neon.Instance != null ? "loaded" : "NOT loaded") + ")");
                if (!string.IsNullOrEmpty(neon.LoadError)) lines.Add("Load error: " + neon.LoadError);
            }
            if (PlayerStore.Instance?.networkUpgrade == null) lines.Add("No run loaded.");
            else
            {
                lines.Add("Day " + StoreStation.GetDayCounter());
                if (!Has(ROOM + "bay_2")) lines.Add("Back room services not registered yet (Neon registers them when the back room loads).");
                else
                {
                    int bays = 1, racks = 0;
                    for (int n = 2; n <= 4; n++) if (Unlocked(ROOM + "bay_" + n)) bays = n;
                    for (int n = 1; n <= 3; n++) if (Unlocked(ROOM + "rack_" + n)) racks = n;
                    lines.Add("Bays open: " + bays + "/4, racks: " + racks + "/3, greenery: " + (Unlocked(ROOM + "plant") ? "yes" : "no"));
                    lines.Add(Has(BENCH_FIT_CARD) ? "Gunsmith bay: printer and bench fit cards present"
                        : Has(ROOM + "fit_0_gunsmith_printer") ? "Gunsmith bay: printer card only (Neon did not see Gunsmith enabled)"
                        : "Gunsmith bay: no fit cards (this Neon build has no gunsmith bay)");
                }
                lines.Add("Neon save keys: " + ModHelper.GetModDataKeys(NEON_ID).Count);
            }
            Gsx.Log.Log("[dev] Neon status: " + string.Join(" | ", lines));
            GenericConfirmationUIManager ui = GenericConfirmationUIManager.Instance;
            if (ui != null)
                ui.OpenPanelSingleButton(string.Join("\n", lines), LocHelper.GetLocalizedMainMenu("confirm"), () => ui.ClosePanel());
        }

        private static void DumpModData()
        {
            List<string> keys = ModHelper.GetModDataKeys(NEON_ID);
            keys.Sort(StringComparer.Ordinal);
            Gsx.Log.Log("[dev] Neon save data: " + keys.Count + " keys");
            foreach (string key in keys)
            {
                string value = ModHelper.GetModData(NEON_ID, key, "") ?? "";
                if (value.Length > 300) value = value.Substring(0, 300) + "... (" + value.Length + " chars)";
                Gsx.Log.Log("[dev]   " + key + " = " + value);
            }
        }

        private static bool Has(string id) =>
            PlayerStore.Instance?.networkUpgrade != null && PlayerStore.Instance.networkUpgrade.ContainsKey(id);

        private static bool Unlocked(string id) =>
            Has(id) && PlayerStore.Instance.networkUpgrade[id].IsUnlocked();

        // ---- back room ------------------------------------------------------------------------

        /// <summary>Unlocks Neon's services in order (each one's unlock action is Neon's own code).</summary>
        private static void UnlockRoom(string what, params string[] ids)
        {
            if (!Has(ids[0]))
            {
                Gsx.Log.Warning("[dev] Neon " + what + ": the back room services are not registered (no run, or Neon's back room did not load).");
                return;
            }
            int done = 0;
            foreach (string id in ids)
            {
                if (!Has(id) || Unlocked(id)) continue;
                PlayerStore.Instance.networkUpgrade[id].Unlock();
                done++;
            }
            Gsx.Log.Log("[dev] Neon " + what + ": " + done + " unlocked");
        }

        private static void SpawnGunsmithBay()
        {
            var items = new List<GameItem>
            {
                Gsx.Make("printer"), Gsx.Make(Bench.ID), PreBuiltItemHelper.EnergyCredit(100),
                Guns.Make(Guns.SERVICE_10, ItemFeatureList.EquipmentCondition.Poor),
            };
            Give("gunsmith bay machines", items, null);
            if (!Has(BENCH_FIT_CARD))
                Gsx.Log.Warning("[dev] Neon has no bench fit card (" + BENCH_FIT_CARD + "): this Neon build has no gunsmith bay, or it did not see Gunsmith enabled.");
        }

        // ---- links ---------------------------------------------------------------------------

        private static void LinkStatus()
        {
            var lines = new List<string>();
            bool crew = Array.TrueForAll(BOARDING_CREW, id => StoreClientListDict.storeClientDict.ContainsKey(id));
            string arms = ModHelper.GetLocalized(NEON_ID, "visitor.faction.arms");
            bool armsText = !string.IsNullOrEmpty(arms) && arms != "visitor.faction.arms" && !arms.Contains("visitor.faction.arms");
            lines.Add("L1 Brinewake arms buyers: " + (crew && armsText ? "yes (Neon has their arms line)" : crew ? "crew registered, but no arms line: older Neon build" : "Brinewake customers not registered"));
            lines.Add("L2 gunsmith bay: " + (Has(BENCH_FIT_CARD) ? "printer + bench cards" : Has(ROOM + "fit_0_gunsmith_printer") ? "printer card only" : PlayerStore.Instance?.networkUpgrade == null ? "no run loaded" : "no fit cards"));
            lines.Add("L4 Dahlia Vey: " + (StoreClientListDict.storeClientDict.ContainsKey(DAHLIA) ? "registered (her keepsake gun needs Neon's L4 build)" : "not registered"));
            lines.Add("L3 Vex's Brinewake line, L5 boarding order: in this Gunsmith build (1.1.0 code)");
            Gsx.Log.Log("[dev] GE x Neon links: " + string.Join(" | ", lines));
            GenericConfirmationUIManager ui = GenericConfirmationUIManager.Instance;
            if (ui != null)
                ui.OpenPanelSingleButton(string.Join("\n", lines), LocHelper.GetLocalizedMainMenu("confirm"), () => ui.ClosePanel());
        }

        private static void BrinewakeBuyer()
        {
            string id = BOARDING_CREW[nextCrew++ % BOARDING_CREW.Length];
            QueueNeon("Brinewake arms buyer " + id, id);
        }

        private static void QueueNeon(string what, string id)
        {
            if (!StoreClientListDict.storeClientDict.ContainsKey(id))
            {
                Gsx.Log.Warning("[dev] " + what + ": Neon has no customer " + id + " (Neon not loaded, or another version).");
                return;
            }
            Queue(what, StoreClientListDict.CreateStoreClient(id));
        }

        private static void Queue(string what, StoreClient client)
        {
            if (PlayerStore.Instance?.storeClientManager == null || client == null)
            {
                Gsx.Log.Warning("[dev] " + what + ": no store or no customer");
                return;
            }
            PlayerStore.Instance.storeClientManager.AddNextClient(client);
            Gsx.Log.Log("[dev] next customer: " + what);
        }

        private static void SpawnSalvageKit()
        {
            var items = new List<GameItem>();
            var missing = new List<string>();
            foreach (string id in new[] { "screwdriver", "rds", "laser", "barrel", "silencer2", "mag_22", "stock" })
            {
                GameItem item = DirectoryMaster.Item(id);
                if (item == null) missing.Add(id); else items.Add(item);
            }
            foreach (GameItem item in items)
                if (item.identifier != "screwdriver")
                    Gsx.Log.Log("[dev] salvage " + item.identifier + " (" + item.unitValue + "): " + string.Join(", ", Salvage.Yield(item).ConvertAll(y => y.count + " " + y.id)));
            Give("salvage kit", items, missing);
        }

        private static void SpawnSellables()
        {
            var items = new List<GameItem>
            {
                Guns.Make(Guns.SERVICE_10, ItemFeatureList.EquipmentCondition.Good),
                Guns.Make(Guns.SLUG_GUN, ItemFeatureList.EquipmentCondition.Good),
            };
            var missing = new List<string>();
            foreach (string id in new[] { "handmade_pistol", "combat_machete", "small_pistol_ammo", "heavy_pistol_ammo", Ammo.AMMO_22_RELOAD, Ammo.AMMO_10_RELOAD })
            {
                GameItem item = DirectoryMaster.Item(id);
                if (item == null) missing.Add(id); else items.Add(item);
            }
            Give("guns and ammo to sell", items, missing);
        }

        private static void Spawn(string what, params string[] ids)
        {
            var items = new List<GameItem>();
            var missing = new List<string>();
            foreach (string id in ids)
            {
                GameItem item = DirectoryMaster.Item(id);
                if (item == null) missing.Add(id);
                else items.Add(item);
            }
            Give(what, items, missing);
        }

        private static void Give(string what, List<GameItem> items, List<string> missing)
        {
            int placed = 0, made = 0;
            foreach (GameItem item in items)
            {
                if (item == null) continue;
                made++;
                Gsx.Give(item);
                if (item.parentInventory != null) placed++;
            }
            DevMenu.Report(what, made, placed, missing);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Button = GunsmithExpansion.DevWindow.Button;

namespace GunsmithExpansion
{
    /// <summary>Test buttons in the mod's own dev window, opened from the game debug panel (F9, Special: "Gunsmith Panel"). Developer tools only (dev.txt next to the exe).</summary>
    internal static class DevMenu
    {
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
            GunMods.MASTERKEY,
            GunMods.TASER_MODULE,
        };

        private static readonly string[] AMMO = { Ammo.AMMO_22_RELOAD, Ammo.AMMO_10_RELOAD, Ammo.AMMO_10_STEEL, Ammo.AMMO_45, Ammo.AMMO_12 };
        private static readonly string[] CRATES = { Crates.PARTS, Crates.AMMO, Crates.WEAPON, Crates.COLLECTOR };

        // GunsItemDirectory and GunModDirectory ids
        private static readonly string[] VANILLA_GUNS = { "printed_gun", "handmade_pistol", "heavy_handmade_pistol", "glock_receiver", "revolver", "smg", "shotgun", "stun_gun", "tazer",
            "decker_smg", "stinger_smg", "double_barrel_shotgun" };
        private static readonly string[] VANILLA_MODS = { "rds", "rds_makeshift", "silencer", "silencer2", "silencer_makeshift", "barrel", "compensator",
            "mag_10mm", "mag_10mm_high", "mag_10mm_ext", "mag_22", "mag_22_high", "mag_22_ext", "mag_10mm_smg", "mag_10mm_smg_high", "mag_10mm_smg_box",
            "laser", "laser2", "laser_toy", "bipod", "gl", "grip", "stock", "short_stock", "internal_springs", "internal_springs_improved",
            "trigger_group", "match_barrel", "pistol_switch", "ammo_display", "grip_gel",
            "scope_compact", "scope_variable", "sight_ar_reflex", "grip_express", "double_barrel_stock", "double_barrel_pistol_grip" };

        private const string WINDOW = "gsx_dev_panel";

        public static void Register()
        {
            // One button in the F9 panel; everything else in the mod's own window, sorted by what it does.
            ModHelper.AddDebugFunction(Gsx.MOD_ID, "Special", "Gunsmith Panel", () => DevWindow.Open(WINDOW, "Vanilla Overhaul - Gunsmith (dev)", Columns), tall: true);
            ModHook.OnReturningStoreEarly += RefillTrips;
            NeonDevMenu.Register();   // its own window, when Neon Undertow is enabled
        }

        public static void Unregister()
        {
            ModHelper.RemoveDebugFunctions(Gsx.MOD_ID);
            ModHook.OnReturningStoreEarly -= RefillTrips;
            DevWindow.Close(WINDOW);
            NeonDevMenu.Unregister();
        }

        private static List<(string title, Button[] buttons)> Columns()
        {
            var gear = new List<Button>
            {
                B("All guns", () => Spawn("guns", GUNS), "Every gun of the mod, new."),
                B("Worn guns", SpawnWornGuns, "Every gun in poor condition, for the refurbishing bench."),
                B("All attachments", () => Spawn("attachments", MODS)),
                B("Vanilla guns + attachments", () => Spawn("vanilla gear", VANILLA_GUNS, VANILLA_MODS),
                    "The game's 9 guns (stun gun and taser included) and its 31 attachments."),
                B("Ammo + ammo cases", () => Spawn("ammo", AMMO, AMMO, AMMO, new[] { AmmoCase.ID, AmmoCase.LARGE_ID }),
                    "Three of each round of the mod, the ammo case and the large ammo case."),
                B("All crates", () => Spawn("crates", CRATES), "Parts, ammo, weapon and collector's crates."),
                B("Less-lethal + gun rack", () => Spawn("less-lethal", LessLethal.GUNS, new[] { LessLethal.KIT, Production.AttachmentChipId(LessLethal.KIT), GunRack.ID }),
                    "The less-lethal guns, the conversion kit, its chip and the gun rack."),
                B("Vex's lucky cats I-III", () => Spawn("lucky cats", new[] { VexCats.CatId(1), VexCats.CatId(2), VexCats.CatId(3) })),
                B("Vex: card + posters", () => Spawn("Vex items", new[] { VexPhone.CARD_ID, VexPoster.ITEM_VEX, VexPoster.ITEM_GAME })),
            };
            var production = new List<Button>
            {
                B("3D printing kit", SpawnPrintingKit,
                    "The game's printer with the metal and CNC modules, a power block and a charged battery, every chip of the mod, the .22 and 10mm presses, the serial reloading, serial CNC and nozzle modules, the material bin, a printed part, ingots, scrap, plastic and gun parts."),
                B("Frames + gun parts", SpawnFrames, "Each printed frame and a gun part to finish it (drop the part on the frame)."),
                B("Refurbishing bench kit", SpawnBenchKit, "The bench, a full battery, a worn Sentinelle 10, 8 gun parts and an ingot: enough to bring it to New."),
                B("Ponder: bench", Guide.OpenBenchPonder, "Opens the manual on the bench's page and plays its animated steps."),
            };
            const string CRATE_TIP = "The next collector's crate holds this, until a collector's crate opens. Not saved.";
            var crate = new List<Button>
            {
                B("Crucible", () => ForceNext(Crucible.ID), CRATE_TIP),
                B("Malorian", () => ForceNext(Guns.MALORIAN), CRATE_TIP),
                B("Gilded pistol", () => ForceNext(Guns.GILDED_PISTOL), CRATE_TIP),
                B("Carbine", () => ForceNext(Guns.CARBINE), CRATE_TIP),
                B("Hand cannon", () => ForceNext(Guns.HAND_CANNON), CRATE_TIP),
                B("Compact SMG", () => ForceNext(Guns.COMPACT_SMG), CRATE_TIP),
                B("Normal roll", () => ForceNext(null), "Back to the crate's own roll."),
            };
            // next in line, like the game's own "Queue ... Gun Order" buttons (AddNextClient)
            var customers = new List<Button>
            {
                B("Gun buyer (Lower Levels)", () => Queue("Lower Levels gun buyer", StoreClientListGun.CreateLLGunBuyer())),
            };
            for (int tier = 1; tier <= 3; tier++)
            {
                int t = tier;
                customers.Add(B("Mod gun order, rank " + t, () => Queue("mod gun order, rank " + t, OrderBuyer(t, Workshop.CreateModOrder(t)))));
            }
            for (int tier = 1; tier <= 3; tier++)
            {
                int t = tier;
                customers.Add(B("Vex's buyer, rank " + t, () => Queue("Vex's buyer, rank " + t, Progression.CreateShadyBuyer(t))));
            }
            customers.Add(B("Concealed-carry order", () => Queue("concealed-carry order", OrderBuyer(3, Workshop.ConcealedCarryOrder()))));
            customers.Add(B("Gun tinkerer", () => Queue("gun tinkerer", Workshop.CreateTinkerer())));
            var night = new List<Button>
            {
                B("Close the store now", CloseStoreNow,
                    "The yes of the game's closing window, right away (store open only). Also sends away customers the game will not dismiss (Vex's visit, the cat courier, scripted customers, inspections)."),
                B("Go to Vex's armory", GoToVex, "Store closed: travels like the night map, without the door's conditions or the trip count."),
                B("Unlimited night trips (on/off)", ToggleUnlimitedTrips, "The game allows one trip a night; on, every return gives one back."),
                // Two routes: the cats only draw buyers for a tier without its permit, so one button giving both would defeat them.
                B("Unlock Vex: black market", () => UnlockVex(false), "Contracts I-III, black market reputation 60 and the 3 lucky cats in the display case. No permit."),
                B("Unlock Vex: gun permits", () => UnlockVex(true), "Contracts I-III and the game's 3 gun permits. The cats then draw nobody."),
                B("+10 order points", () =>
                {
                    Progression.AddOrderPoints(10);
                    Say("Order points: " + Progression.OrderPoints + " (-" + Progression.Discount + "% at Vex)");
                }),
            };
            foreach (var (label, id) in new[] { ("raid (closed)", VexEvents.RAID), ("discount", VexEvents.DISCOUNT),
                         ("special stock", VexEvents.SPECIAL), ("new stock", StationNews.SHIPMENT) })
                night.Add(B("Vex event: " + label, () => Gsx.Log.Log("[dev] " + StartVexEvent(id)), "Starts it now at Vex's armory, ending the current one."));
            // station news Vex follows (StationNews): the game operation plus Vex's event now instead of the next morning.
            // No crackdown: the game keeps the store door shut then; martial law triggers Vex's "Closed" instead.
            var store = new List<Button>
            {
                B("+5000 credits", () => ModHelper.AddCredit(5000)),
                B("Weapon shipment", () => StartNews(OperationListBM.IllegalWeaponShipment(), null), "Game operation: -35% on weapons and ammo; Vex's new stock follows."),
                B("Martial law + Vex closed", () => StartNews(OperationListSec.MartialLaw(), StationNews.LOCKDOWN)),
                B("Gang war", () => StartNews(OperationListBM.GangWar(), null), "Game operation; a gun buyer the next morning, 50%."),
            };
            var checks = new List<Button>
            {
                B("Item self-test", SelfTest, "Creates every item of the mod once. Result in Player.log."),
                B("Back to Debug Panel", () => DevWindow.BackToGamePanel(WINDOW)),
            };

            gear.Add(B("Finishes: painted Glocks", () =>
            {
                foreach (Finish.Def def in Finish.FINISHES)
                {
                    GameItem gun = Gsx.Make("glock_receiver");
                    if (gun == null) continue;
                    Finish.Set(gun, def.id);
                    Gsx.Give(gun);
                }
                foreach (string id in new[] { "rds", "silencer", "compensator" }) Gsx.Give(Gsx.Make(id));
            }, "One Glock per finish, plus a red dot, a silencer and a compensator: the paint must stay under the attachments. Right click > Configure on any owned weapon to change its finish."));
            gear.Add(B("Finishes: unlock all (toggle)", () => Finish.devAll = !Finish.devAll,
                "Offers every finish in the right click menu until the game restarts (not saved). Off: the menu shows the save's real unlocks."));
            gear.Add(B("Finishes: unlock notice", () =>
            {
                Finish.Notify(Finish.FINISHES[1], "Glock");
                Finish.Notify(Finish.FINISHES[7], Gsx.L("gsx_finish_every_gold"));
            }, "Shows two unlock notices in a row (Red Tiger, then Diamond). Real unlocks: sell weapons to customers."));
            gear.Add(B("Masterkey test", () => Spawn("masterkey", new[] { GunMods.MASTERKEY, GunMods.MASTERKEY, "gl", "smg", Guns.CARBINE, "shotgun", Guns.COMPACT_SMG }),
                "Mount the Masterkey on the Peacemaker and the Longsight. Check refusal on the shotgun and Hornet."));
            gear.Add(B("Impulse weapons", () => Spawn("impulse", Impulse.WEAPONS, new[] { Production.AttachmentChipId(Impulse.PROD), Production.AttachmentChipId(Impulse.BATON),
                    Production.AttachmentChipId(Impulse.PISTOL), GunMods.TASER_MODULE, "smg", "shotgun",
                    Impulse.BATTERY, Impulse.DELIMITER, Production.AttachmentChipId(Impulse.BATTERY), Production.AttachmentChipId(Impulse.DELIMITER), "printer_module_melee_batch" }),
                "The three weapons, their chips, the underbarrel taser, a gun that takes it (SMG) and one that refuses it (shotgun). Battery (drop on the baton) and delimiter (drop on the prod or the pistol: contraband 2) with their chips. A Melee Batch Module: +1 weapon per print."));
            gear.Add(B("High-end guns", () => Spawn("high-end guns", RareMaterials.GUNS, new[] { GunMods.ALLOY_LINER, GunMods.BALLISTIC_SIGHT }),
                "The high-end guns, the alloy liner and the ballistic sight."));
            production.Add(B("Perfect ingots", SpawnPerfect, "6 Perfect Purity ingots, 4 electronic parts and a tagged parcel."));
            // print them with the 3D printing kit (printer, both modules, ingots, gun parts)
            production.Add(B("High-end chips + frames", () => Spawn("high-end chips", new[] { Printing.ChipId(Guns.LANCET), Printing.ChipId(Guns.STAMPEDE), Printing.ChipId(Guns.BASTION),
                    Production.AttachmentChipId(GunMods.ALLOY_LINER), Production.AttachmentChipId(GunMods.BALLISTIC_SIGHT),
                    Printing.FrameId(Guns.LANCET), Printing.FrameId(Guns.STAMPEDE), Printing.FrameId(Guns.BASTION) }),
                "Print them with the 3D printing kit."));
            production.Add(B("Filament die + chemistry", () =>
            {
                Spawn("filament die", new[] { ChemFilament.DIE, "blender", "evaporator", "common_chemical", "nutrifruit", "nutrifruit", "nutrifruit", "med_bottle_blue" });
                GameItem bottle = Gsx.Make("med_bottle_red");
                if (bottle == null) return;
                WaterHelper.AddLiquid(bottle, ChemFilament.STARCH, 4 * ChemFilament.STARCH_PER_FILAMENT);
                WaterHelper.AddLiquid(bottle, ChemFilament.ACID, 4 * ChemFilament.ACID_PER_FILAMENT);
                Gsx.Give(bottle);
            }, "The die, the whole chain (blend, add acid, evaporate, die) and a dry starch bottle ready for 4 filaments."));
            production.Add(B("Limited chips", () =>
            {
                Spawn("limited chips", new List<string>(LimitedChip.Ids()).ToArray(), new[] { "printer_plastic", "printer_plastic", "printer_plastic",
                    "printer_plastic", "printer_plastic", "printer_plastic", "scrap_metal", "scrap_metal", "scrap_metal", "scrap_metal" });
                GameItem last = Gsx.Make(LimitedChip.IdOf(Printing.ChipId(Guns.POCKET_PISTOL)));
                if (last == null || !last.IsTag("DURABILITY_TAG")) return;
                DurabilityHelper.SetCurrentDurability(last, 1);
                Gsx.Give(last);
            }, "Every limited copy in its bag (double-click to open), a Viper copy with one print left (to see it wear out) and materials for a few prints."));
            production.Add(B("Special-round presses", () =>
                Spawn("special-round presses", new List<string>(AmmoChips.PressIds()).ToArray(),
                    new[] { "printer_module_metal", Production.AMMO_BATCH, AmmoChips.SUBSONIC_10, AmmoChips.FLECHETTE_12,
                        "metal_ingot", "metal_ingot", "scrap_metal", "scrap_metal", "scrap_metal", "scrap_metal", "printer_plastic", "printer_plastic" }),
                "Every special-round press, a Metal Printing Module, a Serial Reloading Module, one subsonic and one flechette round, materials."));
            production.Add(B("Game item chips", () =>
                Spawn("game item chips", new List<string>(VanillaChips.ChipIds()).ToArray(), new List<string>(VanillaChips.FrameIds()).ToArray(),
                    new[] { "printer_module_metal", "printer_module_cnc", "gun_part", "gun_part", "gun_part", "metal_ingot", "metal_ingot",
                        "metal_ingot", "scrap_metal", "scrap_metal", "scrap_metal", "scrap_metal", "printer_plastic", "printer_plastic", "printer_plastic" }),
                "Every chip for the game's attachments and guns, their three frames, the metal and CNC modules, gun parts and materials."));
            production.Add(B("Chemical ammo", () =>
            {
                var ids = new List<string> { ChemAmmo.CAPSULE, ChemAmmo.CAPSULE, ChemAmmo.CAPSULE, ChemAmmo.CAPSULE, ChemAmmo.CAPSULE, AmmoCase.ID };
                foreach (string round in new[] { "small_pistol_ammo", "heavy_pistol_ammo", Ammo.AMMO_45, Ammo.AMMO_12 }) { ids.Add(round); ids.Add(round); }
                Spawn("chemical ammo", ids.ToArray());
                foreach (ChemAmmo.Trait t in ChemAmmo.TRAITS)
                {
                    GameItem bottle = Gsx.Make("25ml_cylinder");
                    if (bottle == null) continue;
                    int rest = ChemAmmo.CHARGE_UL;
                    foreach (var (liquid, pct) in t.mix)
                    {
                        int part = ChemAmmo.CHARGE_UL * (pct + 5) / 100;
                        WaterHelper.AddLiquid(bottle, liquid, part);
                        rest -= part;
                    }
                    if (rest > 0) WaterHelper.AddLiquid(bottle, "water", rest);
                    Gsx.Give(bottle);
                }
            }, "Capsules, one 25 mL bottle per recipe, plain rounds of every caliber and an ammo case."));
            customers.Add(B("Chemical ammo buyer", () => Queue("chemical ammo buyer", ChemAmmo.CreateBuyer(ChemAmmo.PickWanted() ?? "incendiary")),
                "Wants a trait in stock, else incendiary."));
            production.Add(B("Explosives chain", () =>
            {
                Spawn("explosives chain", new List<string>(Explosives.ChipIds()).ToArray(), new[] { Explosives.MOLD, "restricted_chemical", "common_chemical",
                    "evaporator", Explosives.RAW, Explosives.RAW, Explosives.RAW, "common_electronic", "printer_plastic", Explosives.C4, Explosives.CHARGE });
                Gsx.Give(Explosives.DevMix());
            }, "Mold, both chips, chemical supplies, an evaporator, a dry cylinder ready for 2 raw charges, one print of improvised charges, a C-4 and a charge."));
            customers.Add(B("Vex's explosives order", () => Queue("explosives order", Explosives.CreateOrderBuyer(3)),
                "Wants 3 explosives (C-4, improvised charges, ProbablyNuclear's minibombs), pays 30 % more; each sale adds weapon trafficking."));
            gear.Add(B("FR1-ES (talking gun)", () => Spawn("FR1-ES", new[] { Fries.ID })));
            gear.Add(B(".45 / 12 gauge + 10mm kit", () => Spawn("calibers", new[] { Ammo.AMMO_45, Ammo.AMMO_45, Ammo.AMMO_12, Ammo.AMMO_12, Workshop.PRESS_45, Workshop.PRESS_12,
                    Caliber.KIT, "handmade_pistol", Guns.COMPACT_SMG }),
                ".45 and 12 gauge rounds, their presses, the 10mm caliber kit and two guns to convert."));
            production.Add(B("Autoloader kit + chip pouch", () => Spawn("autoloader", new[] { Autoloader.KIT_ID, ChipPouch.ID, "printer_plastic", "printer_plastic", "printer_plastic",
                    "metal_ingot", "metal_ingot", "gun_part" }), "With plastic, ingots and a gun part."));
            customers.Add(B("Marco (sells FR1-ES)", () => Queue("Marco", Fries.CreateSeller())));
            customers.Add(B("Commission: buyer who orders", () => Queue("commission offer", Commission.CreateOffer(System.Math.Max(1, Commission.PickTier())))));
            customers.Add(B("Commission: buyer back now", () => Queue("commission return", Commission.IsOpen ? Commission.CreateReturn(StoreStation.GetDayCounter()) : null)));
            gear.Add(B("ProbablyNuclear gear", () => Spawn("ProbablyNuclear gear", new[] { ProbablyNuclear.C20R, ProbablyNuclear.C20R_MAGAZINE,
                    ProbablyNuclear.COBRA, ProbablyNuclear.CASELESS_AMMO, ProbablyNuclear.CASELESS_AMMO, ProbablyNuclear.CYBERSUN_PEN,
                    ProbablyNuclear.MINIBOMB, ProbablyNuclear.MINIBOMB, Workshop.PRESS_CASELESS, Ammo.AMMO_220, Ammo.AMMO_220 }),
                "Its C20-R, magazine, Cobra, caseless rounds, Cybersun pen and 2 minibombs, plus our caseless press and 2 of its rounds (ProbablyNuclear must be enabled)."));
            gear.Add(B("Syndicate crate + EMAG", () =>
            {
                GameItem crate = ProbablyNuclear.Enabled ? ProbablyNuclear.MakeSyndicateCrate() : null;
                if (crate == null) { Say("ProbablyNuclear is not enabled, or has no Syndicate crate."); return; }
                Gsx.Give(crate);
                Gsx.Give(Gsx.Make("emag"));
            }, "Its locked Syndicate crate, as our weapon crate gives at rank 3 (1 %), and the EMAG that opens it."));
            customers.Add(B("Syndicate order", () => Queue("Syndicate order", ProbablyNuclear.Enabled ? OrderBuyer(2, Workshop.SyndicateOrder()) : null),
                "Rank 2 order for a caseless gun (ProbablyNuclear must be enabled)."));
            night.Add(B("Vex event: Syndicate stock", () =>
            {
                if (!ProbablyNuclear.Enabled) { Say("ProbablyNuclear is not enabled."); return; }
                Gsx.Log.Log("[dev] " + StartVexEvent(VexEvents.SYNDICATE));
            }, "Vex's Syndicate stock night starts now (ProbablyNuclear must be enabled)."));
            gear.Add(B("FR1-ES save: test kit", () => Spawn("FR1-ES save kit", new[] { "screwdriver", Guns.CARBINE, "shotgun", "smg",
                "revolver", "handmade_pistol", "kitchen_knife", "stun_gun" }),
                "A screwdriver and one weapon per line. Get her chip with \"FR1-ES story: data chip\", drop it on a weapon; back home = the body she left."));
            FriesStory.DevButtons(customers.Add, Queue);
            gear.Add(B("Samm's weapons", () => Spawn("Samm's weapons", new[] { SammWeapons.PIPE, SammWeapons.EDGE }),
                "Places a Pipe Gun and a Liberation Edge in the shop."));
            customers.Add(B("Samm: Pipe Gun seller", () => Queue("Pipe Gun seller",
                SammWeapons.StockSeller(StoreClientListGun.CreateLLGunSeller(), guaranteed: true)),
                "Queues the Lower Levels seller with a worn or fair Pipe Gun."));
            customers.Add(B("Samm: Liberation raider", () => Queue("Liberation Edge raider",
                SammWeapons.StockSeller(StoreClientListRev.CreateRevRaider(), guaranteed: true)),
                "Queues the raider with the blade. A successful offer starts the usual two-day wait for the request."));
            night.Add(B("Samm: test dump search", () =>
            {
                if (MapUIManager.Instance?.Current?.Id != "dumping_ground") { Say("Visit the dumping ground first."); return; }
                if (!ScavHelper.CanScavenge()) { Say("No search available."); return; }
                SammDumpSearchPatch.DevSearch();
            }, "At the dumping ground, uses one normal search and guarantees the worn Pipe Gun if there is room."));
            store.Add(B("Samm: post blade request", () =>
            {
                if (!NetworkUpgrade.IsMarketplaceRequestsUnlocked()) NetworkUpgrade.GetUpgradeById("MARKETPLACE_REQUESTS")?.Unlock();
                Say(SammWeapons.ActivateRequest() ? "Liberation Edge request is on the store PC." : "The marketplace is unavailable.");
            }, "Unlocks the marketplace if needed and posts the seven-day, 500-credit request immediately. An open request keeps its deadline."));
            gear.Add(B("Patron: test pieces", () => Spawn("Patron pieces", new[] { GunMods.GOLD_INLAY, GunMods.GOLD_INLAY, Guns.MALORIAN, "shotgun", "smg", "handmade_pistol" }),
                "Gold inlays, a Malorian and game guns."));
            customers.Add(B("Patron: meet him now", () => Queue("Patron (intro)", Patron.CreateIntro())));
            customers.Add(B("Patron: his visit now", () =>
                Queue("Patron", Patron.Met && !Patron.Done && !Patron.HereToday ? Patron.CreateVisit(StoreStation.GetDayCounter()) : null)));
            store.Add(B("Patron: buy out the store", () =>
            {
                PlayerStore ps = PlayerStore.Instance;
                if (ps == null || ps.IsPropertyPaid) return;
                ModHelper.AddCredit(System.Math.Max(0, ps.GetStoreBuyPrice() - ps.GetCash()));
                ps.BuyOutStore();
            }, "Adds the credits needed and buys the store."));
            store.Add(B("Patron: skip a piece", () => { Patron.DevSkipPiece(); Say(Patron.Status()); }));
            checks.Insert(0, B("Patron: status", () => Say(Patron.Status())));
            customers.Add(B("Antique guns appraisal", () => QueueAntiqueCustomer("antique appraisal", store =>
            {
                for (int i = 0; i < 3; i++)
                {
                    GameItem gun = Appraisal.DevAntique();
                    if (gun != null) store.TryAddDirectSellingItemToTable(gun);
                }
            }), "An appraisal customer with three antique guns."));
            customers.Add(B("Antique appraisal: first customer", QueueAntiqueIntro,
                "Gives the illustrated guide, then queues two Good series II Lancewell revolvers."));
            gear.Add(B("Antique guns + guide", () =>
            {
                Spawn("antique guide", new[] { Appraisal.GUIDE_ID });
                for (int i = 0; i < 3; i++) Gsx.Give(Appraisal.DevAntique());
            }, "The appraisal guide and three antique guns."));
            foreach ((string id, string label) in new[] { ("revolver", "revolver"), (Guns.SNUB_REVOLVER, "snub"), (Guns.HAND_CANNON, "hand cannon") })
                gear.Add(B("Antique kit: " + label, () => SpawnAntiqueKit(id, label),
                    "Five antique " + label + "s: Poor I, Fair II, Good III, Excellent I, Good II with replaced parts (every inspection layer)."));
            // permits and Vex's cover together: both buyers of each tier (VexPapers)
            night.Add(B("Vex: permits + cats (both buyers)", () =>
            {
                UnlockVex(true);
                VexPapers.DevBothStreams();
                Say(VexPapers.DevReport());
            }));
            checks.Insert(0, B("Vex's buyers: status", () => Say(VexPapers.DevReport()), "Security file and buyer streams."));
            night.Add(B("Vex's range: unlock", () => Say(Range.DevUnlock()), "Contracts I-II and the range upgrade, bought yesterday: her store visit and first offer come again."));
            night.Add(B("Vex's range: pick a gun", Range.OnVexClicked, "At her armory: the range's gun window, as a click on Vex."));
            store.Add(B("Parts supplier: next Wild level", () =>
            {
                Progression.RegisterContracts();
                int next = Perks.SupplyLevel() + 1;
                if (next <= 3) { NetworkUpgrade up = ModHelper.GetNetworkUpgrade(Perks.SupplyId(next)); if (up != null) up.state = 2; }
                Say("Parts supplier level " + Perks.SupplyLevel() + ": " + Perks.SupplierChance + " % a night.");
            }, "Buys the next Parts Supplier upgrade (Wild network, Gunsmith card)."));
            night.Add(B("Vex's phone: clear the waits", VexPhone.DevClearWaits, "Buyer and courier free again (a delivery already planned still comes)."));
            store.Add(B("Factions: post every lot", () =>
            {
                // Unlock() again would reset the game's scripted marketplace requests
                if (!NetworkUpgrade.IsMarketplaceRequestsUnlocked()) NetworkUpgrade.GetUpgradeById("MARKETPLACE_REQUESTS")?.Unlock();
                FactionArms.DevPostAll();
                Say(FactionArms.DevReport());
            }, "Unlocks the marketplace and posts every faction lot now."));
            for (int f = 0; f < FactionArms.FACTIONS.Length; f++)
            {
                int faction = f;
                store.Add(B("Factions: +3 " + FactionArms.FACTIONS[f], () =>
                {
                    FactionArms.DevAddPoints(faction, 3);
                    Say(FactionArms.DevReport());
                }));
            }
            gear.Add(B("Faction letter", FactionArms.DevLetter, "The epilogue letter of the leading faction, alone (no reputation, no epilogue)."));
            customers.Add(B("Faction epilogue visitor", () =>
                Queue("Faction epilogue", FactionArms.Leader() >= 0 ? FactionArms.CreateEpilogue(FactionArms.Leader()) : null), "For the leading faction."));
            checks.Insert(0, B("Factions: status", () => Say(FactionArms.DevReport())));

            return new List<(string, Button[])>
            {
                ("Spawn: guns & gear", gear.ToArray()),
                ("Spawn: production", production.ToArray()),
                ("Next collector's crate", crate.ToArray()),
                ("Next customer", customers.ToArray()),
                ("Vex & night", night.ToArray()),
                ("Store, news & checks", store.Concat(checks).ToArray()),   // 6 columns: fits a 1280 px screen
            };
        }

        private static Button B(string name, System.Action action, string tip = null) => DevWindow.B(name, action, tip);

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

        /// <summary>Gives the test set of one antique model and lists each gun's true value.</summary>
        private static void SpawnAntiqueKit(string id, string label)
        {
            var lines = new List<string>();
            foreach (Appraisal.Antique a in Appraisal.DEV_KIT)
            {
                GameItem gun = Appraisal.DevAntique(id, a);
                string what = new[] { "original", "alloy", "copy" }[a.Make] + ", " + a.Condition
                    + (a.Scrubbed ? ", ground serial" : ", series " + a.Series + (a.Symbol ? " (stars)" : ""))
                    + (a.Replaced ? ", replaced parts" : "") + (a.Trigger ? ", match hammer" : "") + (a.Ported ? ", ported" : "");
                if (gun == null) { lines.Add(what + ": not made"); continue; }
                int value = Appraisal.CorrectValue(gun);
                Gsx.Give(gun);
                lines.Add(what + ": " + value + (gun.parentInventory == null ? " (no room)" : ""));
            }
            Say("Antique " + label + "s\n" + string.Join("\n", lines));
        }

        private static void SpawnPerfect()
        {
            int placed = 0;
            List<GameItem> items = RareMaterials.MakePerfect(6);
            items.Add(Gsx.Make(RareMaterials.PARCEL));
            for (int i = 0; i < 4; i++) items.Add(Gsx.Make(RareMaterials.ELECTRONIC));
            foreach (GameItem item in items)
            {
                if (item == null) continue;
                Gsx.Give(item);
                if (item.parentInventory != null) placed++;
            }
            Report("perfect ingots", items.Count, placed, new List<string>());
        }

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
            ids.Add(Production.SERIAL_CNC);
            ids.Add(Production.NOZZLE);
            ids.Add(MaterialBin.ID);
            ids.Add(PrintedParts.ID);
            for (int i = 0; i < 8; i++) ids.Add("metal_ingot");
            for (int i = 0; i < 4; i++) ids.Add("scrap_metal");
            for (int i = 0; i < 6; i++) ids.Add("printer_plastic");
            for (int i = 0; i < 4; i++) ids.Add("gun_part");
            Gsx.Give(PreBuiltItemHelper.EnergyCreditExt());   // the printer's power slot takes a battery, not the power block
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

        private static void QueueAntiqueIntro()
        {
            EmporiumEntry shop = EmporiumEntry.Instance;
            if (PlayerStore.Instance?.storeClientManager == null || shop == null) return;
            if (shop.GetItemCountById(Appraisal.GUIDE_ID) <= 0) Spawn("antique guide", new[] { Appraisal.GUIDE_ID });
            QueueAntiqueCustomer("first antique appraisal", PlaceAntiqueIntroPair);
        }

        private static void PlaceAntiqueIntroPair(PlayerStore store)
        {
            const string model = "revolver";
            var pair = new Appraisal.Antique(ItemFeatureList.EquipmentCondition.Good, 2);
            GameItem original = Appraisal.DevAntique(model, pair);
            if (original != null && store.TryAddDirectSellingItemToTable(original))
            {
                bool paired = false;
                try
                {
                    pair.Replaced = true;
                    GameItem replaced = Appraisal.DevAntique(model, pair);
                    paired = replaced != null && store.TryAddDirectSellingItemToTable(replaced);
                    if (paired) return;
                }
                finally
                {
                    if (!paired) original.Destroy();
                }
            }
            Say("Could not place the appraisal pair. Clear the front counter and queue the customer again.");
        }

        private static void QueueAntiqueCustomer(string label, System.Action<PlayerStore> placeItems)
        {
            StoreClient client = StoreClientListAppraisal.CreateAppraisalRandom();
            Dialogue last = client.mainDialogue;
            while (last.nextDialogue != null) last = last.nextDialogue;
            last.SetEndAction(() =>
            {
                try
                {
                    PlayerStore store = PlayerStore.Instance;
                    if (store != null && EmporiumEntry.Instance != null) placeItems(store);
                }
                catch (System.Exception e)
                {
                    Gsx.Log.Error("Antique appraisal test: " + e);
                }
            });
            Queue(label, client);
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
            if (vexEvent != null) msg += "; " + StartVexEvent(vexEvent);
            Gsx.Log.Log(msg);
        }

        private static string StartVexEvent(string vexEvent)
        {
            // Vex's armory holds one event at a time (NightShop): the current one ends first
            foreach (AfterhourEventDefinition active in AfterhourEvents.GetActive(NightShop.LOCATION_ID))
                ModHelper.EndAfterhourEvent(active.id);
            return "Vex's event " + (ModHelper.StartAfterhourEvent(vexEvent) ? "started" : "NOT started (armory not discovered yet?)");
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
            ids.Add(Workshop.PRESS_CASELESS);
            ids.Add(Ammo.AMMO_220);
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
                    Gsx.Discard(item);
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

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>Plugs the mod's guns into the vanilla gunsmith trade: disassembly parts, vanilla sellers and service
    /// orders, the tinkerer (buys loose attachments), new order kinds and reloading-press chips.</summary>
    internal static class Workshop
    {
        public static void Register()
        {
            ModHook.OnGameLoadedInit += AddServiceGuns;
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnGenerateCustomerNormal += AddTinkerer;
            ModHook.OnGenerateCustomerNormal += StockRetiredGunsmith;
            Settings.Register();
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedInit -= AddServiceGuns;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnGenerateCustomerNormal -= AddTinkerer;
            ModHook.OnGenerateCustomerNormal -= StockRetiredGunsmith;
            RemoveServiceGuns();
        }

        private static void OnNewGame(string scenarioId) => AddServiceGuns();

        public static bool IsModGun(GameItem item) =>
            item != null && item.IsTag("ADV_GUN_TAG") && item.identifier != null && item.identifier.StartsWith("gsx_", StringComparison.Ordinal);

        // ---- 1. disassembly -------------------------------------------------------------
        /// <summary>Parts a mod gun gives back: about its printing cost, never more (no money loop).</summary>
        private static readonly Dictionary<string, (string id, int count)[]> Parts = new Dictionary<string, (string, int)[]>
        {
            { Guns.POCKET_PISTOL, new[] { ("printer_plastic", 1), ("scrap_metal", 1) } },
            { SammWeapons.PIPE, new[] { ("scrap_metal", 2) } },
            { Guns.COMPACT_SMG, new[] { ("printer_plastic", 2), ("gun_part", 1), ("scrap_metal", 1) } },
            { Guns.SLUG_GUN, new[] { ("gun_part", 1), ("scrap_metal", 3) } },
            { Guns.SERVICE_10, new[] { ("gun_part", 2), ("scrap_metal", 2) } },
            { Guns.HAND_CANNON, new[] { ("gun_part", 3), ("scrap_metal", 2) } },
            { Guns.CARBINE, new[] { ("gun_part", 4), ("scrap_metal", 2) } },
            { Guns.GILDED_PISTOL, new[] { ("gun_part", 3), ("scrap_metal", 1) } },
            { Guns.SNUB_REVOLVER, new[] { ("gun_part", 2), ("scrap_metal", 1) } },
            { Guns.FIVE_SEVEN, new[] { ("gun_part", 2), ("printer_plastic", 1), ("scrap_metal", 1) } },   // polymer frame
            { Guns.LL_PISTOL, new[] { ("printer_plastic", 1), ("scrap_metal", 1) } },
            { Guns.RIOT_GUN, new[] { ("gun_part", 1), ("scrap_metal", 2) } },
            // High-end guns give no perfect metal back (worked into the gun): parts, scrap and electronics only.
            { Guns.LANCET, new[] { ("common_electronic", 2), ("gun_part", 1) } },
            { Guns.STAMPEDE, new[] { ("gun_part", 2), ("scrap_metal", 3) } },
            { Guns.BASTION, new[] { ("gun_part", 3), ("scrap_metal", 2) } },
        };

        /// <summary>Any other mod gun: one gun part per 150 credits of value (1 to 6), 2 scrap.</summary>
        private static (string id, int count)[] GenericParts(GameItem gun)
        {
            long value = gun.GetCurrentValue(useRetailMarkup: false, withChild: false, includeEvents: false, forceMarkup: false, 0L);
            int parts = (int)Math.Max(1, Math.Min(6, value / 150));
            return new[] { ("gun_part", parts), ("scrap_metal", 2) };
        }

        public static void Disassemble(GameItem gun)
        {
            GameInventory inventory = gun.parentInventory;
            if (inventory == null) return;
            if (!Parts.TryGetValue(gun.identifier, out var parts)) parts = GenericParts(gun);
            UnloadToStore(gun, inventory);   // attachments and rounds come out first, like vanilla
            gun.Destroy();
            foreach (var (id, count) in parts)
            {
                for (int i = 0; i < count; i++) GraphUtils.EmporiumTryAdd(inventory, Gsx.Make(id));
            }
            RareMaterials.ChipFromFirstTeardown(gun.identifier, inventory);
            AudioManager.Instance?.Play2("modding1");   // the game's gun repair sound
        }

        /// <summary>TryUnloadAll only drops contents into the gun's own parent inventory, which in a gun locker or bench
        /// tray would destroy them with the gun. Same filter, but EmporiumTryAdd falls back to counters and storage.</summary>
        internal static void UnloadToStore(GameItem gun, GameInventory inventory)
        {
            if (gun.IsTag("IS_UNLOAD_DISABLED_TAG") || gun.contentWindow == null) return;
            foreach (GameItem child in GraphUtils.FindChildrenType<GameItem>(gun.contentWindow))
            {
                if (child == null || HydroponicHelper.IsGrowingSeed(child) || child.IsTag("MODULE_STUCK_TAG") || GeneralHelper.IsItemLocked(child)) continue;
                GraphUtils.EmporiumTryAdd(inventory, child);
            }
        }

        /// <summary>A gun in one of our containers (gun locker, refurbishing bench).</summary>
        internal static bool InModContainer(GameItem gun)
        {
            string holder = gun?.parentInventory?.GetParentItem()?.identifier;
            return holder == GunRack.ID || holder == Bench.ID;
        }

        // ---- 2. mod guns in the vanilla trade ------------------------------------------
        public const int SELLER_MOD_GUN_CHANCE = 25;

        /// <summary>Mod guns a vanilla seller of that tier may bring (tier = contraband = permit).</summary>
        private static readonly string[][] SellerGuns =
        {
            new string[0],
            new[] { Guns.POCKET_PISTOL },
            new[] { Guns.SERVICE_10, Guns.SLUG_GUN, Guns.FIVE_SEVEN },
            new[] { Guns.COMPACT_SMG, Guns.HAND_CANNON, Guns.CARBINE, Guns.SNUB_REVOLVER },
        };

        public static void MaybeAddSellerGun(int tier)
        {
            if (PlayerStore.Instance == null || !RNG.Roll(SELLER_MOD_GUN_CHANCE)) return;
            if (RareMaterials.MaybeSell(Progression.ClampTier(tier))) return;
            string[] pool = SellerGuns[Progression.ClampTier(tier)];
            string id = pool[RNG.GetRandomIntExculsive(0, pool.Length)];
            PlayerStore.Instance.AddDirectSellingItemToTable(Guns.Make(id, RNG.Roll(50) ? Cond.Poor : Cond.Fair));
        }

        public const string RETIRED_GUNSMITH_ID = "retired_gunsmith";   // StoreClientListSpec.CreateRetiredGunsmith
        public const int RETIRED_GRIP_DAY = 20, RETIRED_GRIP_CHANCE = 40;   // like his own day-20 chips

        /// <summary>The Retired Gunsmith also lays out mod chips (Warden-10, and from day 20 the Angled Grip at 40%).
        /// No public list, so his end action is wrapped.</summary>
        private static void StockRetiredGunsmith(StoreClientManager manager)
        {
            StoreClient client = manager?.clientStack?.Find(c => c?.identifier == RETIRED_GUNSMITH_ID);
            Dialogue main = client?.mainDialogue;
            if (main == null) return;
            main.endAction -= AddRetiredStock;
            main.endAction += AddRetiredStock;
        }

        private static void AddRetiredStock()
        {
            try
            {
                if (PlayerStore.Instance == null) return;
                PlayerStore.Instance.AddDirectSellingItemToTable(Printing.ChipId(Guns.LL_PISTOL));
                if (StoreStation.GetDayCounter() >= RETIRED_GRIP_DAY && RNG.Roll(RETIRED_GRIP_CHANCE))
                    PlayerStore.Instance.AddDirectSellingItemToTable(Production.AttachmentChipId(GunMods.ANGLED_GRIP));
            }
            catch (Exception error)
            {
                Gsx.Log.Warning("Retired Gunsmith: could not add the extra chips: " + error);
            }
        }

        private static bool serviceGunsAdded;

        /// <summary>Adds mod guns to each tier's GunOrderData.SERVICE_GUNS (vanilla guns only), weighted a bit lower.</summary>
        public static void AddServiceGuns()
        {
            if (serviceGunsAdded) return;
            serviceGunsAdded = true;
            try
            {
                var lists = (ValueTuple<string, int>[][])AccessTools.Field(typeof(GunOrderData), "SERVICE_GUNS").GetValue(null);
                // Less-lethal guns come for a conversion (LessLethal.cs): fit the conversion kit.
                Append(lists, 1, (Guns.POCKET_PISTOL, 25), (Guns.LL_PISTOL, 15));
                Append(lists, 2, (Guns.SERVICE_10, 25), (Guns.SLUG_GUN, 20), (Guns.RIOT_GUN, 12));
                Append(lists, 2, (Guns.FIVE_SEVEN, 20));
                Append(lists, 3, (Guns.COMPACT_SMG, 20), (Guns.HAND_CANNON, 20), (Guns.CARBINE, 15), (Guns.SNUB_REVOLVER, 15));
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Service guns not extended: " + e);
            }
        }

        /// <summary>Mod off: restore the game's lists, or leftover mod guns would be empty items.</summary>
        private static void RemoveServiceGuns()
        {
            if (!serviceGunsAdded) return;
            serviceGunsAdded = false;
            try
            {
                var lists = (ValueTuple<string, int>[][])AccessTools.Field(typeof(GunOrderData), "SERVICE_GUNS").GetValue(null);
                for (int tier = 0; tier < lists.Length; tier++)
                {
                    if (lists[tier] != null) lists[tier] = Array.FindAll(lists[tier], x => x.Item1 == null || !x.Item1.StartsWith("gsx_"));
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Service guns not restored: " + e);
            }
        }

        private static void Append(ValueTuple<string, int>[][] lists, int tier, params ValueTuple<string, int>[] extra)
        {
            var list = new List<ValueTuple<string, int>>(lists[tier]);
            foreach (var e in extra)
            {
                if (!list.Exists(x => x.Item1 == e.Item1)) list.Add(e);
            }
            lists[tier] = list.ToArray();
        }

        // ---- 3. the tinkerer: a buyer for loose attachments ----------------------------
        public const string TINKERER_ID = Gsx.MOD_ID + ".tinkerer";
        /// <summary>% per day with an attachment in the display case (like the game's gun buyers, GUN_BUYERS); never without one.</summary>
        public const int TINKERER_SHOWCASE_CHANCE = 50;
        private const string KEY_TINKERER_DAY = "tinkerer_day";

        /// <summary>% per day, scaled by the player's setting (Settings.TinkererRate), at most 100.</summary>
        internal static int TinkererChance()
        {
            int chance = TINKERER_SHOWCASE_CHANCE;
            chance = chance * Settings.TinkererRate / 100;
            return Math.Min(100, chance);
        }

        private static void AddTinkerer(StoreClientManager manager)
        {
            int day = StoreStation.GetDayCounter();
            if (day < 2 || ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_TINKERER_DAY, -1) == day) return;
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_TINKERER_DAY, day);
            // extra client like Vex's buyers: display-case visitors share the few normal customer slots
            int chance = TinkererChance();
            if (chance <= 0 || ShowcaseAttachment() == null || !RNG.Roll(chance)) return;
            manager.AddClient(CreateTinkerer());
            Gsx.Log.Log("Gun Tinkerer comes today (drawn by the display case).");
        }

        /// <summary>An attachment shown in the display case: it draws the tinkerer, as a gun permit draws gun buyers.</summary>
        internal static GameItem ShowcaseAttachment()
        {
            GameGridInventory showcase = EmporiumEntry.Instance?.showcaseElement;
            return showcase?.childItems.Find(i => i != null && i.IsTag("WEAPON_MOD_TAG"));
        }

        /// <summary>A lower-deck tinkerer who buys loose gun attachments (built like the vanilla scavenger buyer).</summary>
        public static StoreClient CreateTinkerer()
        {
            StoreClient client = new StoreClient();
            client.identifier = TINKERER_ID;
            client.displayName = Gsx.L("tinkerer_name");
            client.spriteName = SpriteDict.GetRandomScavSpriteName();
            client.clientFaction = "FACTION_LOWER_LEVEL";
            StoreClientFactionSetup.InitLowerLevelCitizen(client);
            client.SetBudget(120 + RNG.GetRandomInt(0, 80) + StoreStation.GetDayCounter() / 3);
            client.AddBasicCheck();
            client.clientIntent = StoreClient.ClientIntent.BUY;
            client.mainDialogue.SetText(client.displayName, Gsx.L("tinkerer_greeting_" + RNG.GetRandomInt(1, 3)))
                .NextDialogue()
                .SetText(client.displayName, Gsx.L("tinkerer_budget", client.GetBudget()))
                .SetEndAction(Gsx.EndConversation);
            client.willAcceptItem = (GameItem item) => item.IsTag("WEAPON_MOD_TAG");
            client.clientBuyingTagList.Add("GUN_MOD");
            client.onItemAddedToCounters += AddRankPremium;
            client.onItemAddedToWeighted = delegate(GameItem item)
            {
                Dialogue dialogue = new Dialogue();
                dialogue.SetText(client.displayName, Gsx.L(client.willAcceptItem(item) ? "tinkerer_right_item" : "tinkerer_wrong_item"));
                DialogUIManager.Instance.StartDialogue(dialogue);
            };
            client.AddBasicDialog();
            client.CompleteClientCreation();
            return client;
        }

        /// <summary>Tinkerer premium (%) by the attachment's Vex rank (vanilla ones are rank 0); stays under Vex's 1.4x price.</summary>
        private static readonly int[] RANK_PREMIUM = { 5, 10, 15, 20 };
        private const string PREMIUM_CATEGORY = "gsx_tinkerer_premium";

        private static readonly Dictionary<string, int> MOD_RANK = new Dictionary<string, int>
        {
            { GunMods.SCOPE_2X, 1 }, { GunMods.HEAVY_SUPPRESSOR, 2 }, { GunMods.FOLDING_STOCK, 1 },
            { GunMods.MATCH_TRIGGER, 1 }, { GunMods.REINFORCED_FRAME, 1 },
            { GunMods.BAYONET, 2 },
            { GunMods.GOLD_INLAY, 3 }, { GunMods.OVERPRESSURE_KIT, 3 },
            { GunMods.MASTERKEY, 3 },
            { GunMods.TASER_MODULE, 2 },
            { GunMods.ALLOY_LINER, 3 }, { GunMods.BALLISTIC_SIGHT, 3 },
        };

        internal static int AttachmentRank(string id) => MOD_RANK.TryGetValue(id, out int rank) ? rank : 0;

        /// <summary>One premium per item (ClientTemporary: the game drops it when the item leaves the client area).</summary>
        private static void AddRankPremium(GameItem item)
        {
            if (!GeneralHelper.IsItemOwned(item) || !item.IsTag("WEAPON_MOD_TAG")) return;
            if (item.FindItemFeatureByCategory(PREMIUM_CATEGORY) != null) return;
            int rank = AttachmentRank(item.identifier);
            string label = Gsx.L("tinkerer_premium");
            ItemFeature feature = new ItemFeature(ItemFeature.FeatureType.ClientTemporary)
            {
                identifier = PREMIUM_CATEGORY,
                category = PREMIUM_CATEGORY,
                valueStage = ItemFeature.ValueStage.Market,
                isFeatureMatch = true,
            };
            feature.SetPublicDisplay(label);
            feature.SetActualDisplay(label);
            feature.SetPreExposedValueMod(RANK_PREMIUM[rank]);
            item.AddItemFeature(feature);
        }

        // ---- 4. orders for the mod's gun classes ---------------------------------------
        public const int MOD_ORDER_CHANCE = 20;   // % of the non-service orders of a tier

        private static GunOrderRequirement Req(string id, int value, int reward = 0, bool atMost = false) =>
            new GunOrderRequirement { id = id, value = value, reward = reward, isMustBeLargerThan = !atMost };

        /// <summary>One of the mod's order kinds for that tier ("at most" means strictly below).</summary>
        public static GunOrderData CreateModOrder(int tier)
        {
            switch (tier)
            {
                case 1:
                    if (!PocketOrderOpen || RNG.Roll(TRAINING_CHANCE)) return TrainingOrder();
                    return PocketOrder();
                case 2:   // compact 10mm sidearm: 10mm, at most 13 cells, real firepower
                    if (NeonLink.Enabled && RNG.Roll(BOARDING_CHANCE)) return BoardingOrder();
                    if (ProbablyNuclear.Enabled && RNG.Roll(SYNDICATE_CHANCE)) return SyndicateOrder();
                    return new GunOrderData
                    {
                        tier = 2,
                        baseReward = 200 + RNG.GetRandomInt(0, 10),
                        dialogText = Gsx.L("order_compact"),
                        mandatoryRequirements =
                        {
                            new GunOrderRequirement { id = "GUN_CALIBER_TAG", value = 10, isCaliber = true },
                            Req("GUN_SIZE_TAG", 14, atMost: true),
                            Req("GUN_CURRENT_FIREPOWER_TAG", 28),
                        },
                        bonusRequirements =
                        {
                            Req("GUN_SIZE_TAG", 12, 40, atMost: true),
                            Req("GUN_CURRENT_RELIABILITY_TAG", 45, 40),
                            Req("GUN_CURRENT_ERGONOMICS_TAG", 50, 35),
                            Req("GUN_SUPPRESSED_TAG", 0, 30),
                        },
                    };
                default:
                    if (RNG.Roll(CONCEALED_CHANCE)) return ConcealedCarryOrder();
                    // marksman: long and accurate
                    return new GunOrderData
                    {
                        tier = 3,
                        baseReward = 360 + RNG.GetRandomInt(0, 10),
                        dialogText = Gsx.L("order_marksman"),
                        mandatoryRequirements = { Req("GUN_CURRENT_ACCURACY_TAG", 65), Req("GUN_SIZE_TAG", 18) },
                        bonusRequirements =
                        {
                            Req("GUN_CURRENT_ACCURACY_TAG", 75, 70),
                            Req("GUN_CURRENT_ACCURACY_TAG", 85, 80),
                            Req("GUN_CURRENT_RECOIL_TAG", 45, 60),
                            Req("GUN_CURRENT_FIREPOWER_TAG", 55, 65),
                            Req("GUN_SUPPRESSED_TAG", 0, 40),
                        },
                    };
            }
        }

        /// <summary>Share of the mod's rank 1 orders that are training orders once pocket orders are open.</summary>
        internal const int TRAINING_CHANCE = 50;

        /// <summary>Pocket orders wait for Vex's contract II or the Weapon Permit II.</summary>
        internal static bool PocketOrderOpen => Progression.Tier >= 2 || Progression.HasPermit(2);

        /// <summary>Pocket gun: fewer than 8 inventory cells (vanilla pistols are about 10).</summary>
        internal static GunOrderData PocketOrder() => new GunOrderData
        {
            tier = 1,
            baseReward = 95 + RNG.GetRandomInt(0, 10),
            dialogText = Gsx.L("order_pocket"),
            mandatoryRequirements = { Req("GUN_SIZE_TAG", 8, atMost: true), Req("GUN_CURRENT_FIREPOWER_TAG", 10) },
            bonusRequirements =
            {
                Req("GUN_SIZE_TAG", 7, 30, atMost: true),
                Req("GUN_SIZE_TAG", 6, 35, atMost: true),
                Req("GUN_CURRENT_ERGONOMICS_TAG", 60, 35),
                Req("GUN_CURRENT_RELIABILITY_TAG", 35, 30),
            },
        };

        /// <summary>Training drills: an unconverted less-lethal gun (LessLethalOrderPatch). Its "firepower below" requirement,
        /// which the game never makes, is what marks the order (IsTrainingOrder).</summary>
        internal const int TRAINING_FIREPOWER = 13;

        internal static GunOrderData TrainingOrder() => new GunOrderData
        {
            tier = 1,
            baseReward = 80 + RNG.GetRandomInt(0, 10),
            dialogText = Gsx.L("order_training"),
            mandatoryRequirements = { Req("GUN_CURRENT_FIREPOWER_TAG", TRAINING_FIREPOWER, atMost: true) },
            bonusRequirements =
            {
                Req("GUN_CURRENT_RELIABILITY_TAG", 45, 25),
                Req("GUN_CURRENT_ERGONOMICS_TAG", 50, 25),
                Req("GUN_CURRENT_ACCURACY_TAG", 45, 20),
            },
        };

        // Tier and value too, so another mod's "firepower below" order is never taken for ours.
        internal static bool IsTrainingOrder(GunOrderData order) =>
            order != null && !order.isServiceOrder && order.tier == 1 && order.mandatoryRequirements != null && order.mandatoryRequirements.Exists(
                r => r != null && r.id == "GUN_CURRENT_FIREPOWER_TAG" && !r.isMustBeLargerThan && r.value == TRAINING_FIREPOWER);

        /// <summary>With ProbablyNuclear enabled, a share of the rest of the rank 2 orders ask for its caseless caliber (220,
        /// the Cobra): nothing left behind. Good condition meets 2 of 4 bonuses, Excellent all of them (same cap as the
        /// compact 10mm). ModOrderPatch keeps the game's order until the player owns such a gun.</summary>
        internal const int SYNDICATE_CHANCE = 35;
        private const int CASELESS_CALIBER = 220;

        internal static GunOrderData SyndicateOrder() => new GunOrderData
        {
            tier = 2,
            baseReward = 200 + RNG.GetRandomInt(0, 10),
            dialogText = Gsx.L("order_syndicate"),
            mandatoryRequirements =
            {
                new GunOrderRequirement { id = "GUN_CALIBER_TAG", value = CASELESS_CALIBER, isCaliber = true },
                Req("GUN_CURRENT_FIREPOWER_TAG", 22),
            },
            bonusRequirements =
            {
                Req("GUN_CURRENT_ACCURACY_TAG", 70, 35),
                Req("GUN_CURRENT_RECOIL_TAG", 75, 30),
                Req("GUN_CURRENT_ERGONOMICS_TAG", 60, 35),
                Req("GUN_CURRENT_RELIABILITY_TAG", 45, 35),
            },
        };

        /// <summary>Half of the mod's rank 3 orders are concealed carry, half marksman.</summary>
        private const int CONCEALED_CHANCE = 50;

        /// <summary>Concealed carry: rank 3 firepower in under 8 cells (vanilla pistols are 10). Only the snub revolver passes.</summary>
        internal static GunOrderData ConcealedCarryOrder() => new GunOrderData
        {
            tier = 3,
            baseReward = 360 + RNG.GetRandomInt(0, 10),
            dialogText = Gsx.L("order_concealed"),
            mandatoryRequirements = { Req("GUN_SIZE_TAG", 9, atMost: true), Req("GUN_CURRENT_FIREPOWER_TAG", 44) },
            bonusRequirements =
            {
                Req("GUN_CURRENT_FIREPOWER_TAG", 52, 65),
                Req("GUN_CURRENT_ERGONOMICS_TAG", 70, 60),
                Req("GUN_CURRENT_RELIABILITY_TAG", 60, 60),
                Req("GUN_CURRENT_STYLE_TAG", 45, 50),
            },
        };

        /// <summary>With Neon Undertow enabled (NeonLink), half of the rank 2 orders come from its Brinewake Free Fleet: a short
        /// (under 14 cells), hard-hitting, reliable boarding gun. Neon is detected by mod id, with no DLL reference.</summary>
        internal const int BOARDING_CHANCE = 50;

        internal static GunOrderData BoardingOrder() => new GunOrderData
        {
            tier = 2,
            baseReward = 205 + RNG.GetRandomInt(0, 10),
            dialogText = Gsx.L("order_boarding"),
            mandatoryRequirements =
            {
                Req("GUN_SIZE_TAG", 14, atMost: true),
                Req("GUN_CURRENT_FIREPOWER_TAG", 30),
                Req("GUN_CURRENT_RELIABILITY_TAG", 40),
            },
            bonusRequirements =
            {
                Req("GUN_CURRENT_RELIABILITY_TAG", 55, 40),
                Req("GUN_CURRENT_FIREPOWER_TAG", 40, 40),
                Req("GUN_CURRENT_RECOIL_TAG", 45, 30),
                Req("GUN_CURRENT_ERGONOMICS_TAG", 50, 30),
            },
        };

        // ---- 5. reloading presses --------------------------------------------------------
        public const string PRESS_CHIP_SPRITE = "gsx_press_chip";   // Recipes/sprites.txt (16x16, the four presses)
        public const string PRESS_22 = "gsx_press_22";
        public const string PRESS_10 = "gsx_press_10";
        public const string PRESS_45 = "gsx_press_45";
        public const string PRESS_12 = "gsx_press_12";
        public const string PRESS_CASELESS = "gsx_press_caseless";   // ProbablyNuclear's caliber; sold by Vex only while it is enabled

        public static bool IsPress(string id) => id == PRESS_22 || id == PRESS_10 || id == PRESS_45 || id == PRESS_12 || id == PRESS_CASELESS || AmmoChips.IsPress(id);

        public static void RegisterItems(ModItemDirectory dir)
        {
            // Profit per cycle matches the game's box cutter chip (about +26 at base speed 24).
            // .22: 1 scrap -> 3 rounds, 1 cycle. 10mm: 2 scrap -> 4 rounds, 2 cycles (Metal Printing Module).
            dir.Add(PRESS_22, () => Press(PRESS_22, 260, 20, Ammo.AMMO_22_RELOAD, 3, 1, null));
            dir.Add(PRESS_10, () => Press(PRESS_10, 380, 30, Ammo.AMMO_10_RELOAD, 4, 2, Printing.METAL_MODULE_TAG));
            // .45: 4 scrap -> 3 rounds in 3 cycles (Metal Printing Module); 12 gauge: 1 spool + 2 scrap -> 2 shells.
            dir.Add(PRESS_45, () => Press(PRESS_45, 400, 50, Ammo.AMMO_45, 3, 4, Printing.METAL_MODULE_TAG));
            dir.Add(PRESS_12, () => Press(PRESS_12, 400, 30, Ammo.AMMO_12, 2, 2, Printing.METAL_MODULE_TAG, plastic: 1));
            // caseless: 1 spool + 2 scrap -> 4 rounds of ours (never its id: gone with that mod, it would print an empty item)
            dir.Add(PRESS_CASELESS, () => Press(PRESS_CASELESS, 400, 30, Ammo.AMMO_220, 4, 2, Printing.METAL_MODULE_TAG, plastic: 1));
        }

        /// <summary>A printer chip drawn from the vanilla chip sprite at run time (no game file shipped).</summary>
        private static GameItem Press(string id, long value, int progress, string output, int outputCount, int scrap, string machineTag, int plastic = 0)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, PRESS_CHIP_SPRITE);   // blue, apart from the gun chips
            chip.name = Gsx.L(id + "_name");
            chip.shortDescription = Gsx.L(id + "_desc");
            chip.unitValue = value;
            chip.EnableTag("PRINTER_CHIP_TAG");
            if (plastic > 0)
                MachineProgressHelper.SetAdditionalRequiredItems(chip, new List<(string, int)> { ("printer_plastic", plastic), ("scrap_metal", scrap) });
            else
                MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, "scrap_metal", scrap);
            MachineProgressHelper.InitProgressSourceItem(chip, progress, output, useDefaultTooltip: true, outputCount, machineTag);
            AudioHelper.InitSmallModule(chip);
            return chip;
        }
    }

    // ---- Harmony ---------------------------------------------------------------------------

    /// <summary>The screwdriver on a mod gun: parts back instead of nothing.</summary>
    [HarmonyPatch(typeof(GunHelper), nameof(GunHelper.DisassembleWeapon), new[] { typeof(GameItem) })]
    internal static class ModGunDisassemblyPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(ModGunDisassemblyPatch));

        private static bool Prefix(GameItem targetItem)
        {
            if (targetItem != null && targetItem.IsTag(FriesSoul.DISK)) return false;   // the screwdriver takes her chip out instead
            if (!Workshop.IsModGun(targetItem))
            {
                // A game gun in our locker or bench: unload its attachments to the store first, then the game strips it.
                if (targetItem != null && targetItem.IsTag("ADV_GUN_TAG") && Workshop.InModContainer(targetItem))
                {
                    try { Workshop.UnloadToStore(targetItem, targetItem.parentInventory); }
                    catch (Exception e) { Gsx.Log.Error("Disassembly of " + targetItem.identifier + ": " + e); }
                }
                return true;
            }
            if (Fries.Is(targetItem))
            {
                // it cannot be taken apart: warnings, then its emergency beacon
                FriesVoice.Safe("screwdriver", () => FriesTrouble.OnScrewdriver(targetItem));
                return false;
            }
            try
            {
                Workshop.Disassemble(targetItem);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Disassembly of " + targetItem.identifier + ": " + e);
            }
            return false;
        }
    }

    /// <summary>Vanilla gun sellers may also lay out a mod gun of their tier.</summary>
    [HarmonyPatch]
    internal static class SellerModGunPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(StoreClientListGun), nameof(StoreClientListGun.CreateLLGunSeller), new Type[0]);
            yield return AccessTools.DeclaredMethod(typeof(StoreClientListGun), nameof(StoreClientListGun.CreateMercGunSeller), new Type[0]);
            yield return AccessTools.DeclaredMethod(typeof(StoreClientListGun), nameof(StoreClientListGun.CreateULGunSeller), new Type[0]);
        }

        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(SellerModGunPatch));

        private static void Postfix(System.Reflection.MethodBase __originalMethod, StoreClient __result)
        {
            try
            {
                if (__result?.mainDialogue == null) return;
                int tier = __originalMethod.Name == nameof(StoreClientListGun.CreateLLGunSeller) ? 1
                    : __originalMethod.Name == nameof(StoreClientListGun.CreateMercGunSeller) ? 2 : 3;
                __result.mainDialogue.endAction += () => Workshop.MaybeAddSellerGun(tier);
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(SellerModGunPatch), e);
            }
        }
    }

    /// <summary>Turns part of each tier's non-service orders into the mod's kinds. Runs first; orders made by another mod's
    /// prefix or with a tier the game never makes are left alone.</summary>
    [HarmonyPatch]
    internal static class ModOrderPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(StoreClientListGun), nameof(StoreClientListGun.GetRandomBasicOrder), new Type[0]);
            yield return AccessTools.DeclaredMethod(typeof(StoreClientListGun), nameof(StoreClientListGun.GetRandomMidOrder), new Type[0]);
            yield return AccessTools.DeclaredMethod(typeof(StoreClientListGun), nameof(StoreClientListGun.GetRandomHighOrder), new Type[0]);
        }

        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(ModOrderPatch));

        [HarmonyPriority(Priority.First)]
        private static void Postfix(ref GunOrderData __result, bool __runOriginal)
        {
            if (!__runOriginal || __result == null || __result.tier < 1 || __result.tier > 3) return;
            if (__result == null || __result.isServiceOrder || StoreStation.GetDayCounter() < Settings.OrderDay || !RNG.Roll(Settings.OrderShare)) return;
            try
            {
                GunOrderData order = Workshop.CreateModOrder(__result.tier);
                // The mod's orders may need a size or caliber the player's guns lack: keep the game's order until
                // the player owns a gun that meets the mandatory requirements.
                EmporiumEntry shop = EmporiumEntry.Instance;
                bool training = Workshop.IsTrainingOrder(order);
                if (order == null || shop == null || !shop.GetAllOwnedItems().Any(item => item != null && item.IsTag("ADV_GUN_TAG")
                    && LessLethal.IsUnconverted(item) == training
                    && order.mandatoryRequirements.All(requirement => requirement.IsMet(item)))) return;
                __result = order;
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Mod gun order failed, the game's order is kept: " + e);
            }
        }
    }

    /// <summary>Adds the tinkerer to the Clientele prediction when an attachment is in the display case. His factory
    /// returns no client, so the game never rolls him on its own slots; Workshop.AddTinkerer rolls him as an extra
    /// client. His name is answered too.</summary>
    [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.GetDisplayCasePrediction), new System.Type[0])]
    internal static class TinkererShowcasePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(TinkererShowcasePatch));

        private static void Postfix(List<(string, int, string)> __result)
        {
            try
            {
                if (__result == null || StoreStation.Instance == null || StoreStation.GetDayCounter() < 2) return;
                GameItem attachment = Workshop.ShowcaseAttachment();
                int chance = Workshop.TinkererChance();
                if (attachment != null && chance > 0 && !__result.Exists(e => e.Item1 == Workshop.TINKERER_ID))
                    __result.Add((Workshop.TINKERER_ID, chance, attachment.identifier));
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(TinkererShowcasePatch), e);
            }
        }
    }

    [HarmonyPatch(typeof(StoreClientListDict), nameof(StoreClientListDict.CreateStoreClient), new[] { typeof(string) })]
    internal static class TinkererFactoryPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(TinkererFactoryPatch));

        private static bool Prefix(string identifier, ref StoreClient __result)
        {
            if (identifier != Workshop.TINKERER_ID) return true;
            __result = null;   // rolled by Workshop.AddTinkerer, not on the game's slots
            return false;
        }
    }

    [HarmonyPatch(typeof(StoreClientListDict), nameof(StoreClientListDict.GetClientDisplayName), new[] { typeof(string) })]
    internal static class TinkererNamePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(TinkererNamePatch));

        private static bool Prefix(string identifier, ref string __result)
        {
            if (identifier != Workshop.TINKERER_ID) return true;
            __result = Gsx.L("tinkerer_name");
            return false;
        }
    }
}

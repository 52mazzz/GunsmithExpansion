using System;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>
    /// The mod's progression, built on the game's own systems. Vex's stock grows with three contracts sold in the Wild
    /// network (on the vanilla "Gunsmith" card, under the gun permits). Contract N's stock shows while the player has
    /// a COVER for tier N, by one of two routes:
    ///  - legal: gun permit N (granted at Security 20/50/80, revoked below 0/30/60); vanilla gun buyers come;
    ///  - black market: Black Market reputation 20/40/60 (the thresholds of the BM perks Broker / Reliable / Network);
    ///    the guns stay contraband, Vex sends her own buyers (+25%), and every delivery is weapon trafficking for the
    ///    game's investigation system (SecData.CheckSoldContraband).
    /// The order book: each delivered gun order (vanilla or mod gun) gives points (order tier, +1 when every bonus is
    /// met); every 10 points take 5% off Vex's prices, up to 20%. No game hook covers a delivered order or its price,
    /// so GunOrderData gets Harmony postfixes.
    /// </summary>
    internal static class Progression
    {
        // ---- contracts -------------------------------------------------------------
        public static readonly int[] CONTRACT_COST = { 0, 250, 500, 800 };
        /// <summary>Black Market reputation that covers tier N (the game's BM perk thresholds).</summary>
        public static readonly int[] BLACK_MARKET_REP = { 0, 20, 40, 60 };

        /// <summary>Contract N needs only contract N-1 (the cover is checked when Vex hangs her stock); listing it first
        /// also keeps the contracts on one card row (NetworkUpgradeLayout.PlaceCard).</summary>
        private static string[] Prerequisites(int n) => n <= 1 ? new string[0] : new[] { ContractId(n - 1) };

        /// <summary>Vanilla card of the gun permits: the contracts sit next to them.</summary>
        private const string NETWORK_SUBTITLE = "Gunsmith";

        public static string ContractId(int n) => "GSX_VEX_CONTRACT_" + n;

        public static void Register()
        {
            // Not here: AddNetworkUpgrade reads PlayerStore.Instance, which builds the store if it is missing, and at mod load
            // that constructor throws and disables the whole mod. Contracts are added once a game exists: before a save is
            // read (the game merges mod upgrades into it) and when a new game starts.
            ModHook.OnGameLoadedInit += RegisterContracts;
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnGameLoadedLate += MigrateLoyaltyCard;
            ModHook.OnGameLoadedLate += SyncContractPrerequisites;
            ModHook.OnShutterOpenedLate += GiveMissingSigns;
            ModHook.OnGenerateCustomerNormal += AddScenarioBuyers;
            ModHook.OnHandlingNightlyServicesLate += PlanShadyBuyer;
            RegisterExtraBuyers(true);
        }

        public static void Unregister()
        {
            ModHelper.RemoveNetworkUpgrades(Gsx.MOD_ID);
            contractsRegistered = false;
            ModHook.OnGameLoadedInit -= RegisterContracts;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnGameLoadedLate -= MigrateLoyaltyCard;
            ModHook.OnGameLoadedLate -= SyncContractPrerequisites;
            ModHook.OnShutterOpenedLate -= GiveMissingSigns;
            ModHook.OnGenerateCustomerNormal -= AddScenarioBuyers;
            ModHook.OnHandlingNightlyServicesLate -= PlanShadyBuyer;
            RegisterExtraBuyers(false);
        }

        /// <summary>A save keeps its own copy of each upgrade's prerequisites (NetworkUpgrade.prerequisite is serialized):
        /// saves from when the contracts needed GUN_PERMIT_N get the current list; another mod's prerequisite is kept.
        /// </summary>
        private static void SyncContractPrerequisites()
        {
            for (int n = 1; n <= 3; n++)
            {
                NetworkUpgrade upgrade = ModHelper.GetNetworkUpgrade(ContractId(n));
                if (upgrade?.prerequisite == null) continue;
                upgrade.prerequisite.RemoveAll(id => id != null && (id.StartsWith("GUN_PERMIT_", StringComparison.Ordinal)
                    || id.StartsWith("GSX_VEX_CONTRACT_", StringComparison.Ordinal)));
                upgrade.prerequisite.AddRange(Prerequisites(n));
            }
        }

        private static bool contractsRegistered;

        private static void OnNewGame(string scenarioId) => RegisterContracts();

        public static void RegisterContracts()
        {
            if (contractsRegistered) return;
            contractsRegistered = true;
            for (int n = 1; n <= 3; n++)
            {
                int level = n;
                string[] prerequisites = Prerequisites(level);
                ModHelper.AddNetworkUpgrade(Gsx.MOD_ID, ContractId(level), CONTRACT_COST[level], NETWORK_SUBTITLE,
                    title: Gsx.Localized("contract_" + level + "_title"),
                    description: Gsx.Localized("contract_" + level + "_desc"),
                    onUnlock: () => OnContractSigned(level),
                    // Textures/gsx_net_contract_N.png: 36x36 like the game's network icons, in the gray / cream / purple of its tiers.
                    iconKey: Gsx.Sprite("gsx_net_contract_" + level),
                    prerequisites: prerequisites,
                    alreadyBought: Gsx.Localized("contract_" + level + "_bought"));
            }
            Perks.RegisterSupply();
        }

        public static bool IsSigned(int n) => n <= 0 || ModHelper.IsNetworkUpgradeUnlocked(ContractId(n));

        public static bool AnySigned => IsSigned(1);

        public static bool HasPermit(int n) => PlayerStore.Instance != null && PermitHelper.HavePermit("FIREARM", n);

        public static int BlackMarketRep => PlayerStore.Instance != null ? StoreReputation.GetBMReputation() : 0;

        /// <summary>Black market cover of tier n: the reputation, or Vex's lucky cat of that tier still
        /// held (VexCats: like a permit, it covers until it is taken back, 20 points lower).</summary>
        public static bool HasBlackMarketCover(int n) => BlackMarketRep >= BLACK_MARKET_REP[ClampTier(n)] || VexCats.Held(ClampTier(n));

        public static int ClampTier(int tier) => Math.Max(1, Math.Min(3, tier));

        /// <summary>
        /// A buyer the mod adds on top of the game's (Vex's phone, the Clandestine's early days, the gang war). The game keeps
        /// one client per identifier (StoreClientManager.ClientGenCheck), so each source gets its own id; a shared one would
        /// drop a buyer that was paid for. The id is also in the game's client list (CreateStoreClient / GetClientDisplayName).
        /// </summary>
        public static StoreClient ExtraBuyer(int tier, bool shady, string source = SOURCE_PHONE, GunOrderData order = null)
        {
            tier = ClampTier(tier);
            StoreClient client = shady ? CreateShadyBuyer(tier, order) : CreateGunBuyer(tier, order);
            client.identifier = ExtraBuyerId(tier, shady, source);
            return client;
        }

        public const string SOURCE_PHONE = "extra", SOURCE_SCENARIO = "scenario", SOURCE_NEWS = "news", SOURCE_COMMISSION = "commission";
        private static readonly string[] Sources = { SOURCE_PHONE, SOURCE_SCENARIO, SOURCE_NEWS, SOURCE_COMMISSION };

        private static string ExtraBuyerId(int tier, bool shady, string source) =>
            (shady ? SHADY_BUYER_ID + tier : Gsx.MOD_ID + ".gun_buyer_" + tier) + "_" + source;

        private static void RegisterExtraBuyers(bool add)
        {
            for (int n = 1; n <= 3; n++)
            {
                int tier = n;
                foreach (bool shady in new[] { false, true })
                    foreach (string source in Sources)
                    {
                        bool s = shady;
                        string src = source;
                        if (add) StoreClientListDict.storeClientDict[ExtraBuyerId(tier, s, src)] = () => ExtraBuyer(tier, s, src);
                        else StoreClientListDict.storeClientDict.Remove(ExtraBuyerId(tier, s, src));
                    }
            }
        }

        public static StoreClient CreateGunBuyer(int tier, GunOrderData order = null)
        {
            switch (ClampTier(tier))
            {
                case 1: return order != null ? StoreClientListGun.CreateLLGunBuyer(order) : StoreClientListGun.CreateLLGunBuyer();
                case 2: return order != null ? StoreClientListGun.CreateMercGunBuyer(order) : StoreClientListGun.CreateMercGunBuyer();
                default: return order != null ? StoreClientListGun.CreateULBuyer(order) : StoreClientListGun.CreateULBuyer();
            }
        }

        /// <summary>Tier N is covered by gun permit N or by enough Black Market reputation.</summary>
        public static bool HasCover(int n) => HasPermit(n) || HasBlackMarketCover(n);

        /// <summary>Vex's stock level: 0 = basic stock (after her visit), else the highest N with contract N signed and
        /// tier N covered.</summary>
        public static int Tier
        {
            get
            {
                int tier = 0;
                for (int n = 1; n <= 3; n++)
                {
                    if (IsSigned(n) && HasCover(n)) tier = n;
                    else break;
                }
                return tier;
            }
        }

        /// <summary>Highest open tier reached without its gun permit (black market route), or 0. The vanilla buyers of that
        /// tier need the permit, so Vex sends hers.</summary>
        public static int ShadyTier
        {
            get
            {
                int shady = 0;
                for (int n = 1; n <= Tier; n++)
                {
                    if (!HasPermit(n)) shady = n;
                }
                return shady;
            }
        }

        /// <summary>Signs contracts 1..n without paying (starting scenario, old saves).</summary>
        public static void GrantContracts(int n)
        {
            RegisterContracts();
            for (int i = 1; i <= Math.Min(n, 3); i++)
            {
                NetworkUpgrade upgrade = ModHelper.GetNetworkUpgrade(ContractId(i));
                if (upgrade != null) upgrade.state = 2;
            }
        }

        private static void OnContractSigned(int n)
        {
            VexIntro.MarkIntroduced();
            Gsx.Log.Log("Vex contract " + n + " signed.");
            GiveSign(n);
        }

        // ---- firearm signs, like the game's Weapon Permits I and III (NetworkUpgradeList: GUN_PERMIT_I / _III) ----
        private static readonly string[] CONTRACT_SIGN = { null, "sign_firearm", null, "sign_firearm_heavy" };
        private static readonly string[] SAME_LEVEL_PERMIT = { null, "GUN_PERMIT_I", null, "GUN_PERMIT_III" };

        private static string SignKey(int n) => "contract_sign_" + n;

        /// <summary>Contract n's sign, once, on the back counter. None if the game's permit of that level already gave
        /// it, nor for contract I in the Clandestine start (the start gives that sign).</summary>
        private static void GiveSign(int n)
        {
            try
            {
                if (n < 1 || n > 3 || CONTRACT_SIGN[n] == null || EmporiumEntry.Instance == null) return;
                if (ModHelper.GetModDataBool(Gsx.MOD_ID, SignKey(n), false)) return;
                if (ModHelper.IsNetworkUpgradeUnlocked(SAME_LEVEL_PERMIT[n])
                    || (n == 1 && ModHelper.IsStartingScenario(Perks.SCENARIO)))
                {
                    ModHelper.SetModDataBool(Gsx.MOD_ID, SignKey(n), true);
                    return;
                }
                GameItem sign = Gsx.Make(CONTRACT_SIGN[n]);
                GraphUtils.EmporiumTryAdd(EmporiumEntry.Instance.backInvinvElement, sign);
                // A full store destroys the sign: retry at the next shutter opening.
                if (sign == null || sign.parentInventory == null) return;
                ModHelper.SetModDataBool(Gsx.MOD_ID, SignKey(n), true);
                Gsx.Log.Log("Vex contract " + n + ": " + CONTRACT_SIGN[n] + " given.");
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Contract sign: " + e);
            }
        }

        /// <summary>Contracts signed before the signs came with them, or granted (start, old saves): at opening time.</summary>
        private static void GiveMissingSigns()
        {
            for (int n = 1; n <= 3; n++)
                if (IsSigned(n)) GiveSign(n);
        }

        /// <summary>Saves from before the contracts: the loyalty card tier becomes that many contracts, once.</summary>
        private const int OLD_LOYALTY_TIER2 = 1500, OLD_LOYALTY_TIER3 = 5000;   // credits spent at Vex's

        private static void MigrateLoyaltyCard()
        {
            if (ModHelper.GetModDataBool(Gsx.MOD_ID, "contracts_migrated", false)) return;
            ModHelper.SetModDataBool(Gsx.MOD_ID, "contracts_migrated", true);
            int spent = ModHelper.GetModDataInt(Gsx.MOD_ID, "loyalty_spent", 0);
            int oldTier = spent >= OLD_LOYALTY_TIER3 ? 3 : spent >= OLD_LOYALTY_TIER2 ? 2 : spent > 0 ? 1 : 0;
            if (oldTier > 0)
            {
                GrantContracts(oldTier);
                VexIntro.MarkIntroduced();
                Gsx.Log.Log("Old save: loyalty tier " + oldTier + " (" + spent + " credits spent) converted into " + oldTier + " contract(s).");
            }
        }

        // ---- order book --------------------------------------------------------------
        private const string KEY_POINTS = "order_points";
        public const int POINTS_PER_STEP = 10;
        public const int DISCOUNT_PER_STEP = 5;
        public const int MAX_DISCOUNT = 20;

        public static int OrderPoints => ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_POINTS, 0);

        public static void AddOrderPoints(int points)
        {
            if (points <= 0) return;
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_POINTS, OrderPoints + points);
        }

        public static int Discount => Math.Min(MAX_DISCOUNT, OrderPoints / POINTS_PER_STEP * DISCOUNT_PER_STEP);

        public static int PointsToNextStep =>
            Discount >= MAX_DISCOUNT ? 0 : POINTS_PER_STEP - OrderPoints % POINTS_PER_STEP;

        /// <summary>Points for one delivered order: its tier, +1 if every bonus was met.</summary>
        public static int PointsFor(GunOrderData order, GameItem gun)
        {
            int points = ClampTier(order.tier);
            if (gun != null && order.bonusRequirements != null && order.bonusRequirements.Count > 0
                && order.CountBonusMet(gun) >= order.bonusRequirements.Count)
            {
                points++;
            }
            return points;
        }

        // ---- Vex's buyers (black market route) -----------------------------------------
        public const string SHADY_BUYER_ID = Gsx.MOD_ID + ".shady_buyer_";
        /// <summary>
        /// Base % chance per day of each tier's buyer, the game's own (ShowcaseHelper.GUN_BUYERS: ll 50, merc 40, ul 35),
        /// raised for each day without one (GetGunBuyerChance: base x (2 + days missed) / 2). They come like the game's:
        /// drawn by Vex's lucky cat of their tier (VexCats), on the game's normal customer slots.
        /// </summary>
        private static readonly int[] SHADY_BASE_CHANCE = { 0, 50, 40, 35 };
        public const int SHADY_PREMIUM_PERCENT = 25;   // on the whole order price
        private const string KEY_SHADY_MISSED = "shady_buyer_missed_";   // + tier: days without one (StoreClientManager.gunBuyerDaysMissed*)

        /// <summary>Does tier n have Vex's buyers? Open (contract and cover) and no permit: with the permit the game's own
        /// buyer comes instead, and the gun is no contraband (her +25% would come without the risk).</summary>
        public static bool IsShadyStream(int n) => n >= 1 && n <= 3 && n <= Tier && !HasPermit(n);

        internal static int ShadyMissed(int n) => ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_SHADY_MISSED + n, 0);
        internal static void SetShadyMissed(int n, int days) => ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_SHADY_MISSED + n, days);

        /// <summary>Today's chance of tier n's buyer: tier I 50, 75, 100%; II 40, 60, 80, 100%; III 35, 52, 70, 87, 100%,
        /// times the gun market like the game's buyers (ShowcaseHelper.GetGunBuyerChance; weapons -35%: 50 -> 32%).</summary>
        public static int ShadyBuyerChance(int n)
        {
            int baseChance = SHADY_BASE_CHANCE[ClampTier(n)];
            if (HasPermit(n)) baseChance = VexPapers.PermitBase(baseChance);   // next to the game's legal buyer
            int chance = Math.Min(100, baseChance * (2 + ShadyMissed(n)) / 2);
            float market = Math.Max(0f, 1f + GunOrderData.GetMarketModifierPercent() / 100f);
            return Math.Max(0, Math.Min(100, (int)Math.Round((double)(chance * market))));   // Mathf.RoundToInt = Math.Round
        }

        /// <summary>Can Vex's buyers come on that day? Not on the Clandestine Gunsmith start's days 1 (Vex's visit), 3 and 5,
        /// which have their scripted buyer. Day 2 (the scripted seller, who buys nothing) is open.</summary>
        internal static bool ShadyDayAllowed(int day)
        {
            if (ShadyTier <= 0 && !VexPapers.AnyBothStreams()) return false;
            return !(ModHelper.IsStartingScenario(Perks.SCENARIO) && (day == 1 || IsScenarioBuyerDay(day)));
        }

        /// <summary>At night (with the game's nightly services): the Clandestine Gunsmith start's scripted buyers are
        /// announced in the night report, worded like the game's referrals (mech_nightlog_criminal_network). The cats'
        /// buyers are not; their chance shows in the Clientele panel.</summary>
        private static void PlanShadyBuyer()
        {
            int tomorrow = StoreStation.GetDayCounter() + 1;
            if (ModHelper.IsStartingScenario(Perks.SCENARIO) && IsScenarioBuyerDay(tomorrow) && !HasPermit(1)
                && PlayerStore.Instance != null)
                PlayerStore.Instance.AddNightLog(Gsx.L("nightlog_shady_buyer"));
        }

        /// <summary>
        /// A vanilla gun buyer of that tier (same orders, same negotiation screen), marked as Vex's: the order pays +25%
        /// (ShadyPremiumPatch) and gives Black Market reputation (OrderDeliveredPatch). An unpermitted gun is still
        /// weapon trafficking (SecData.CheckSoldContraband). Named like the game's buyer of that tier plus "(Vex)"
        /// (shady_buyer_name, around the ClientName table's own name). Keeps the game buyer's portrait and takes the
        /// black market faction (dark bubble; a dismissed buyer costs Black Market reputation; the game halves the crime
        /// of a sale to it, SecData.ApplyCrimeModifier).
        /// </summary>
        public static StoreClient CreateShadyBuyer(int tier, GunOrderData order = null)
        {
            tier = ClampTier(tier);
            StoreClient client = CreateGunBuyer(tier, order);
            client.identifier = SHADY_BUYER_ID + tier;
            string oldName = client.displayName;
            client.displayName = Gsx.L("shady_buyer_name", oldName);   // "{0} (Vex)"
            StoreClientFactionSetup.InitBlackMarket(client);
            RenameDialogues(client, oldName, client.displayName);
            // first line: they say who sent them (the order itself follows, unchanged)
            client.mainDialogue?.SetText(client.displayName, Gsx.L("shady_buyer_hello_" + RNG.GetRandomInt(1, 3)));
            return client;
        }

        /// <summary>The vanilla factory titled its lines with the old name: every line the client says gets the new one.</summary>
        private static void RenameDialogues(StoreClient client, string oldName, string newName)
        {
            var seen = new System.Collections.Generic.HashSet<Dialogue>();
            var todo = new System.Collections.Generic.Stack<Dialogue>();
            foreach (System.Reflection.FieldInfo f in typeof(StoreClient).GetFields())
            {
                if (f.FieldType == typeof(Dialogue) && f.GetValue(client) is Dialogue d) todo.Push(d);
            }
            while (todo.Count > 0)
            {
                Dialogue d = todo.Pop();
                if (d == null || !seen.Add(d)) continue;
                if (d.title == oldName) d.title = newName;
                if (d.nextDialogue != null) todo.Push(d.nextDialogue);
                if (d.choices != null) foreach (var c in d.choices) if (c.Item2 != null) todo.Push(c.Item2);
            }
        }

        public static int CurrentShadyBuyerTier()
        {
            string id = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint()?.identifier;
            if (id == null || !id.StartsWith(SHADY_BUYER_ID, StringComparison.Ordinal)) return 0;
            string rest = id.Substring(SHADY_BUYER_ID.Length);   // "2", or "2_<source>" (ExtraBuyer)
            int cut = rest.IndexOf('_');
            if (cut >= 0) rest = rest.Substring(0, cut);
            return int.TryParse(rest, out int tier) ? tier : 0;
        }

        // ---- the Clandestine Gunsmith's first clients ----------------------------------
        private const string KEY_SCENARIO_CLIENT_DAY = "scenario_client_day";

        /// <summary>
        /// The vanilla Gunsmith start gets scripted gun clients on days 1, 2 and 4 (StoreClientManager.HandleSkipClient).
        /// Ours too, but without a permit its buyers are Vex's, and day 1 is her own visit, so they come on days 3 and 5;
        /// the vanilla seller stays on day 2.
        /// </summary>
        public const int SCENARIO_SELLER_DAY = 2;
        public static bool IsScenarioBuyerDay(int day) => day == 3 || day == 5;

        private static void AddScenarioBuyers(StoreClientManager manager)
        {
            if (!ModHelper.IsStartingScenario(Perks.SCENARIO)) return;
            int day = StoreStation.GetDayCounter();
            if (day != SCENARIO_SELLER_DAY && !IsScenarioBuyerDay(day)) return;
            if (ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_SCENARIO_CLIENT_DAY, -1) == day) return;
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_SCENARIO_CLIENT_DAY, day);
            if (day == SCENARIO_SELLER_DAY)
            {
                manager.AddClient(StoreClientListGun.CreateLLGunSeller());
            }
            else
            {
                if (HasPermit(1)) manager.AddClient(ExtraBuyer(1, shady: false, SOURCE_SCENARIO));
                else
                {
                    manager.AddClient(ExtraBuyer(1, shady: true, SOURCE_SCENARIO));
                    SetShadyMissed(1, 0);
                }
            }
        }

        // ---- mod guns by order tier ---------------------------------------------------
        /// <summary>Order tier of each mod gun = its contraband level = the permit that covers it.</summary>
        public static int OrderTierOf(string gunId)
        {
            switch (gunId)
            {
                case SammWeapons.PIPE:
                case Guns.POCKET_PISTOL: return 1;
                case Guns.SERVICE_10:
                case Guns.SLUG_GUN:
                case Guns.FIVE_SEVEN:
                case Guns.FRIES:
                case Guns.GILDED_PISTOL: return 2;
                case Guns.COMPACT_SMG:
                case Guns.HAND_CANNON:
                case Guns.CARBINE:
                case Guns.MALORIAN:
                case Guns.SNUB_REVOLVER: return 3;
                // Uncapped guns: none, they are not for orders (owning one must not cut the service orders)
                default: return RareMaterials.IsRareGun(gunId) ? 3 : 0;
            }
        }
    }

    [HarmonyPatch(typeof(GunOrderData), nameof(GunOrderData.OnOrderAccepted), new System.Type[0])]
    internal static class OrderDeliveredPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(OrderDeliveredPatch));

        private static void Postfix(GunOrderData __instance)
        {
            try
            {
                VexPapers.OnDelivered(__instance);   // first, own try: counted even if a later step fails
                Commission.OnDelivered(__instance);
                Patron.OnDelivered(__instance);   // own try
                FriesStory.OnOrderDelivered();
                int before = Progression.Discount;
                int points = Progression.PointsFor(__instance, GunOrderData.ResolveOrderGun());
                Progression.AddOrderPoints(points);
                Gsx.Log.Log("Order book: +" + points + " (" + Progression.OrderPoints + " points, Vex discount " + Progression.Discount + "%).");
                if (Progression.Discount > before)
                {
                    Gsx.Log.Log("Vex discount raised to " + Progression.Discount + "%.");
                }
                // One of Vex's buyers: the black market hears about it (+1 / +2 / +3).
                int shady = Progression.CurrentShadyBuyerTier();
                if (shady > 0)
                {
                    StoreReputation.ModReputation("FACTION_BLACK_MARKET", shady);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Order book: " + e);
            }
        }
    }

    /// <summary>Vex's buyers pay a risk premium on the whole order. Then an order never pays less than the delivered gun's
    /// own worth (base, condition and attachments; no contraband, event or retail markup), so a good gun is not sold at a
    /// loss, while buying a gun from Vex (1.4x its value at best) to deliver it still earns nothing. Service and "best"
    /// orders keep the game's pay. Shown in the order screen too.</summary>
    [HarmonyPatch(typeof(GunOrderData), nameof(GunOrderData.GetTotalReward), new[] { typeof(GameItem) })]
    internal static class ShadyPremiumPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(ShadyPremiumPatch));

        private static void Postfix(GunOrderData __instance, GameItem gun, ref int __result)
        {
            try
            {
                if (__result > 0 && Progression.CurrentShadyBuyerTier() > 0)
                {
                    __result = (int)Math.Round(__result * (100 + Progression.SHADY_PREMIUM_PERCENT) / 100.0);
                }
                if (gun != null && __result > 0 && !__instance.isServiceOrder && !__instance.isBestOrder)
                    __result = Math.Max(__result, OwnWorth(gun));
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(ShadyPremiumPatch), e);
            }
        }

        /// <summary>GameItem.GetCurrentValue with innate features only (condition, print quality), like ComposeStagedValue.</summary>
        internal static int OwnWorth(GameItem gun)
        {
            long innate = 0;
            if (gun.itemFeatures != null)
                foreach (ItemFeature f in gun.itemFeatures)
                    if (f != null && !f.isDisabled && f.GetValueStage() == ItemFeature.ValueStage.Innate) innate += f.GetCurrentValueMod();
            double own = (gun.unitValue + gun.GetComplexeItemValue()) * Math.Max(0.0, 1.0 + innate / 100.0);
            return (int)Math.Round(own) + gun.GetItemMiscValue(useMarkup: false, withChild: true, includeEvents: false, forceMarkup: false, inheritClientMods: false);
        }
    }

    /// <summary>The game favors service orders (the client brings their own gun) when the player owns no gun of the
    /// order's tier, but only knows vanilla guns (GunOrderData.TIER_GUN_IDS): mod guns count too.</summary>
    [HarmonyPatch(typeof(GunOrderData), nameof(GunOrderData.PlayerHasGunOfTier), new[] { typeof(int) })]
    internal static class ModGunTierPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(ModGunTierPatch));

        private static void Postfix(int tier, ref bool __result)
        {
            if (__result || EmporiumEntry.Instance == null) return;
            foreach (GameItem item in EmporiumEntry.Instance.GetAllOwnedItems())
            {
                if (item.IsTag("ADV_GUN_TAG") && Progression.OrderTierOf(item.identifier) == tier)
                {
                    __result = true;
                    return;
                }
            }
        }
    }
}

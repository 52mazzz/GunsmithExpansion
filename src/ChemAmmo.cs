using System;
using System.Collections.Generic;
using System.Linq;

namespace GunsmithExpansion
{
    /// <summary>
    /// Chemical rounds. A charge capsule (a tool, not a liquid container) used on any owned liquid container draws
    /// 25 mL of its mix; the mix decides the trait (shares of the game's liquids, CURRENT_PART_* tags). The charged
    /// capsule used on a plain round of a known caliber uses that round up and gives one of our chemical rounds
    /// (game items are never altered); on a chemical round it adds a second trait. Two traits at most; the
    /// tranquilizer takes no other, incendiary and toxic never mix. Value and contraband follow the traits; the
    /// rounds stay AMMUNITION with their caliber, so the game's ammo buyers take them. A buyer of our own asks for
    /// one trait the player has in stock and pays a premium for it.
    /// </summary>
    internal static class ChemAmmo
    {
        public const string CAPSULE = "gsx_chem_capsule";
        public const string BUYER_ID = Gsx.MOD_ID + ".chem_ammo_buyer";

        // saved with the item (SaveManager.EncodeNode keeps every tag)
        private const string TRAITS_TAG = "GSX_CHEM_TRAITS";          // round: trait ids, comma separated
        private const string BASE_VALUE_TAG = "GSX_CHEM_BASE_VALUE";  // round: value of the round it was made from
        private const string CHARGE_TAG = "GSX_CHEM_CHARGE";          // capsule: trait id, empty = not charged
        private const string DOSES_TAG = "GSX_CHEM_DOSES";            // capsule: doses left

        public const int DOSES = 5;                 // one dose per round
        public const int DOSE_UL = 5000;            // 5 mL of mix per round (1 mL = 1000)
        public const int CHARGE_UL = DOSES * DOSE_UL;
        public const int DOSE_VALUE = 3;
        public const int CAPSULE_VALUE = 15;        // DOSES x DOSE_VALUE
        public const int MAX_TRAITS = 2;
        public const int RISK_PER_LEVEL = 6;        // the game's AP rounds: +6 for one contraband level
        public const int BASE_CONTRABAND = 1;       // every accepted base round

        public sealed class Trait
        {
            public string id;
            public (string liquid, int minPercent)[] mix;
            public int contraband;
            public int value;        // per round, before the contraband premium
            public bool alone;       // takes no other trait
        }

        // Checked in this order. Values (3 x the capsule dose + 3 x a raw reagent, or + an extract
        // at its worth as the game's dust).
        public static readonly Trait[] TRAITS =
        {
            new Trait { id = "tranquilizer", mix = new[] { ("dream_cap_extract", 30) }, contraband = 2, value = 23, alone = true },
            new Trait { id = "toxic", mix = new[] { ("nightmare_extract", 30) }, contraband = 3, value = 23 },
            new Trait { id = "incendiary", mix = new[] { ("alcohol", 40), ("lipobond_agent", 15) }, contraband = 3, value = 9 },
            new Trait { id = "corrosive", mix = new[] { ("acid", 60) }, contraband = 2, value = 9 },
            // no armor-piercing trait: AP is a hard core, made by the AP presses (AmmoChips)
        };

        // fire burns the poison off
        public static readonly (string a, string b)[] INCOMPATIBLE = { ("incendiary", "toxic") };

        public static readonly Dictionary<int, string> ROUNDS = new Dictionary<int, string>
        {
            { 22, "gsx_chem_round_22" },
            { 10, "gsx_chem_round_10" },
            { 45, "gsx_chem_round_45" },
            { 12, "gsx_chem_round_12" },
        };

        // plain rounds only, game and mod; never another mod's (its own state would be lost)
        private static readonly HashSet<string> BASES = new HashSet<string>
        {
            "small_pistol_ammo", "heavy_pistol_ammo", Ammo.AMMO_22_RELOAD, Ammo.AMMO_10_RELOAD,
            Ammo.AMMO_45, Ammo.AMMO_12,
        };

        // value of a factory-fresh chemical round, before its traits are read back from a save
        private static readonly Dictionary<int, int> PLAIN_VALUE = new Dictionary<int, int> { { 22, 12 }, { 10, 20 }, { 45, 36 }, { 12, 40 } };

        public static bool IsRound(GameItem item) => item != null && ROUNDS.ContainsValue(item.identifier);

        public static Trait Find(string id) => Array.Find(TRAITS, t => t.id == id);

        // ---- items --------------------------------------------------------------------------------

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(CAPSULE, CreateCapsule);
            foreach (var pair in ROUNDS)
            {
                int caliber = pair.Key;
                string id = pair.Value;
                dir.Add(id, () => CreateRound(id, caliber));
            }
        }

        private static GameItem CreateRound(string id, int caliber)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            item.name = Gsx.L(id + "_name");
            item.flavorText = Gsx.L("gsx_chem_round_flavor");
            item.SetValue(PLAIN_VALUE[caliber]);
            ContrabandHelper.InitContrabandItem(item, BASE_CONTRABAND);
            item.SetGameItemType("AMMUNITION");
            item.ModifyTag("GUN_CALIBER_TAG", state => state.Enable().SetInt(caliber));
            item.ModifyTag("AMMO_TYPE_TAG", state => state.Enable().SetString("NORMAL_AMMO"));
            return item;
        }

        private static GameItem CreateCapsule()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(CAPSULE).SetSpriteAndShapeFromMod(Gsx.MOD_ID, CAPSULE);
            item.name = Gsx.L(CAPSULE + "_name");
            item.shortDescription = Gsx.L(CAPSULE + "_desc");
            item.SetValue(CAPSULE_VALUE);
            item.SetGameItemType("TOOL");
            // like the game's kits (StorageExpansionHelper.CreateKit): owned capsule on an owned target
            item.maySelectSlotItemFunc = (GameItem s, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(s);
            item.canSelectSlotItemFunc = (GameItem s, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(s);
            item.mayThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(item.mayThisTargetItemFunc, (Func<GameItem, GameItem, bool>)MayUse);
            item.canThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(item.canThisTargetItemFunc, (Func<GameItem, GameItem, bool>)CanUse);
            item.onThisTargetItemFunc = (Action<GameItem, GameItem>)Delegate.Combine(item.onThisTargetItemFunc, (Action<GameItem, GameItem>)Use);
            return item;
        }

        // ---- tags ---------------------------------------------------------------------------------

        public static List<string> TraitsOf(GameItem round)
        {
            if (round == null || !round.IsTag(TRAITS_TAG)) return new List<string>();
            string s = round.GetTagReadonly(TRAITS_TAG).GetString() ?? "";
            return s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Where(id => Find(id) != null).ToList();
        }

        public static string ChargeOf(GameItem capsule)
        {
            if (capsule == null || !capsule.IsTag(CHARGE_TAG)) return null;
            string id = capsule.GetTagReadonly(CHARGE_TAG).GetString();
            return Find(id) != null && DosesOf(capsule) > 0 ? id : null;
        }

        public static int DosesOf(GameItem capsule) =>
            capsule != null && capsule.IsTag(DOSES_TAG) ? capsule.GetTagReadonly(DOSES_TAG).GetInt() : 0;

        public static bool Incompatible(string a, string b)
        {
            if (a == b) return true;
            if ((Find(a)?.alone ?? false) || (Find(b)?.alone ?? false)) return true;
            return INCOMPATIBLE.Any(p => (p.a == a && p.b == b) || (p.a == b && p.b == a));
        }

        /// <summary>Base value + traits + 6 per contraband level above the base round's.</summary>
        public static long ValueOf(long baseValue, IList<string> traits)
        {
            long value = baseValue;
            int level = BASE_CONTRABAND;
            foreach (string id in traits)
            {
                Trait t = Find(id);
                if (t == null) continue;
                value += t.value;
                level = Math.Max(level, t.contraband);
            }
            return value + RISK_PER_LEVEL * (level - BASE_CONTRABAND);
        }

        public static int ContrabandOf(IList<string> traits)
        {
            int level = BASE_CONTRABAND;
            foreach (string id in traits) level = Math.Max(level, Find(id)?.contraband ?? 0);
            return level;
        }

        // ---- the mix ------------------------------------------------------------------------------

        private static int Part(GameItem container, string liquid) =>
            container.GetTagReadonly(Liquid.GetCurrentPartFromId(liquid)).GetInt();

        /// <summary>The trait a container's mix gives, or null (less than one charge, or no recipe matched).</summary>
        public static Trait MixTrait(GameItem container)
        {
            // a wine bottle takes and gives nothing but wine (WineHelper)
            if (container == null || !container.IsTag("LIQUID_CONTAINER_TAG") || container.IsTag("WINE_CONTAINER_TAG")) return null;
            long total = WaterHelper.GetTotalVolume(container);
            if (total < CHARGE_UL) return null;
            foreach (Trait t in TRAITS)
            {
                if (t.mix.All(m => Part(container, m.liquid) * 100L >= m.minPercent * total)) return t;
            }
            return null;
        }

        /// <summary>Takes one charge from the container, as the game pours out of a source (WaterHelper.TransferLiquid).</summary>
        private static void Draw(GameItem container)
        {
            int[] take = WaterHelper.SplitProportionally(WaterHelper.GetLiquidParts(container), CHARGE_UL);
            for (int i = 0; i < Liquid.Liquids.Count && i < take.Length; i++)
            {
                string part = Liquid.Liquids[i].currentPart;
                int left = Math.Max(0, container.GetTagReadonly(part).GetInt() - take[i]);
                container.ModifyTag(part, state => state.Enable().SetInt(left), skipValidate: true);
            }
            WaterFeatureHelper.OnLiquidContainerPourOutOf(container);   // price, water feature, sprite
            WaterHelper.UpdateWaterBottleSound(container);
        }

        // ---- the capsule on a target --------------------------------------------------------------

        private static bool Owned(GameItem a, GameItem b) => a != null && b != null && GeneralHelper.IsItemOwned(a, b);

        private static bool IsBase(GameItem item) =>
            item != null && BASES.Contains(item.identifier) && item.IsTag("GUN_CALIBER_TAG")
            && ROUNDS.ContainsKey(item.GetTagReadonly("GUN_CALIBER_TAG").GetInt());

        // always in an inventory; plain rounds may be stacked by other mods, ours are treated one at a time
        private static bool IsAmmoTarget(GameItem item) =>
            item != null && (IsBase(item) || (IsRound(item) && item.unitCount <= 1)) && item.parentInventory != null;

        // our case, or the game's ammo box once unpacked (a packed one is sealed)
        private static bool IsBox(GameItem item) =>
            AmmoCase.IsCase(item) || (item.IsTag("AMMO_BOX_TAG") && !item.IsTag("AMMO_BOX_PACKAGED_TAG"));

        private static bool MayUse(GameItem capsule, GameItem target)
        {
            try
            {
                if (capsule?.identifier != CAPSULE || !Owned(capsule, target)) return false;
                if (ChargeOf(capsule) == null)
                    return target.IsTag("LIQUID_CONTAINER_TAG") && !target.IsTag("WINE_CONTAINER_TAG") && WaterHelper.GetTotalVolume(target) >= CHARGE_UL;
                return IsAmmoTarget(target) || IsBox(target);
            }
            catch (Exception e) { PatchGuard.Fail("ChemAmmo.MayUse", e); return false; }
        }

        private static bool CanUse(GameItem capsule, GameItem target)
        {
            try
            {
                if (!MayUse(capsule, target)) return false;
                string charge = ChargeOf(capsule);
                if (charge == null) return MixTrait(target) != null;
                if (IsBox(target)) return RoundsIn(target).Any(r => Accepts(r, charge));
                return Accepts(target, charge);
            }
            catch (Exception e) { PatchGuard.Fail("ChemAmmo.CanUse", e); return false; }
        }

        /// <summary>The round can take this trait: a plain round always, a chemical one if it has room and no clash.</summary>
        private static bool Accepts(GameItem round, string trait)
        {
            if (!IsAmmoTarget(round)) return false;
            if (IsBase(round)) return true;
            List<string> traits = TraitsOf(round);
            return traits.Count < MAX_TRAITS && traits.All(t => !Incompatible(t, trait));
        }

        private static List<GameItem> RoundsIn(GameItem box) =>
            GraphUtils.FindAllChildrenType<GameItem>(box).Where(i => i != null && i != box && IsAmmoTarget(i)).ToList();

        private static void Use(GameItem capsule, GameItem target)
        {
            try
            {
                if (!CanUse(capsule, target)) return;
                string charge = ChargeOf(capsule);
                if (charge == null)
                {
                    Trait trait = MixTrait(target);
                    Draw(target);
                    capsule.ModifyTag(CHARGE_TAG, state => state.Enable().SetString(trait.id));
                    capsule.ModifyTag(DOSES_TAG, state => state.Enable().SetInt(DOSES));
                    AudioHelper.DropperDraw();
                    return;
                }
                // a stack counts once per round
                List<GameItem> rounds = (IsBox(target) ? RoundsIn(target) : new List<GameItem> { target })
                    .SelectMany(r => Enumerable.Repeat(r, Math.Max(1, r.unitCount))).ToList();
                foreach (GameItem round in rounds)
                {
                    if (DosesOf(capsule) <= 0) break;
                    if (!Accepts(round, charge)) continue;
                    if (!Treat(round, charge)) continue;
                    int left = DosesOf(capsule) - 1;
                    capsule.ModifyTag(DOSES_TAG, state => state.Enable().SetInt(left));
                }
                AudioHelper.DropperDrop();
                if (DosesOf(capsule) <= 0) capsule.Destroy();   // used up, like the game's kits
                else capsule.SetValue(DosesOf(capsule) * DOSE_VALUE);
            }
            catch (Exception e) { PatchGuard.Fail("ChemAmmo.Use", e); }
        }

        /// <summary>One round takes the trait. A plain round leaves its inventory and ours takes its place there; if ours
        /// does not fit, the plain round goes back and nothing is used. False: nothing changed.</summary>
        private static bool Treat(GameItem round, string trait)
        {
            if (IsRound(round))
            {
                List<string> traits = TraitsOf(round);
                traits.Add(trait);
                Apply(round, round.GetTagReadonly(BASE_VALUE_TAG).GetInt(), traits);
                return true;
            }
            int caliber = round.GetTagReadonly("GUN_CALIBER_TAG").GetInt();
            GameItem chem = Gsx.Make(ROUNDS[caliber]);
            if (chem == null) return false;
            GameInventory where = round.parentInventory;
            Apply(chem, round.unitValue, new List<string> { trait });
            // a stolen round stays stolen (fencing crime, StolenHelper / SecData)
            if (StolenHelper.IsStolenItem(round)) StolenHelper.SetHeat(chem, round.GetTagReadonly("STOLEN_VALUE_INT").GetInt());
            if (round.unitCount > 1)
            {
                // a stack: ours goes in first, then one round leaves the stack
                if (where == null || GraphUtils.TryAcceptAll(where, chem) > 0) { Gsx.Discard(chem); return false; }
                Gsx.Discard(round.GetSplitItem(1));
                return true;
            }
            if (where == null || !where.Expel(round))
            {
                Gsx.Discard(chem);
                return false;
            }
            if (GraphUtils.TryAcceptAll(where, chem) == 0)   // returns what it could not place
            {
                round.Destroy();
                return true;
            }
            // ours does not fit (another mod's filter, a shape that changed): put the round back, drop ours
            Gsx.Discard(chem);
            if (GraphUtils.TryAcceptAll(where, round) > 0 || round.parentInventory == null) Gsx.Give(round);
            return false;
        }

        private static void Apply(GameItem round, long baseValue, List<string> traits)
        {
            if (baseValue <= 0) baseValue = round.unitValue;
            round.ModifyTag(BASE_VALUE_TAG, state => state.Enable().SetInt((int)baseValue));
            round.ModifyTag(TRAITS_TAG, state => state.Enable().SetString(string.Join(",", traits)));
            round.SetValue(ValueOf(baseValue, traits));
            int level = ContrabandOf(traits);
            // like Caliber.RaiseContraband: a permit of the new level covers it again, as a new item
            PermitHelper.RemoveRestrictedClass(round);
            ContrabandHelper.InitContrabandItem(round, level);
            if (PlayerStore.Instance != null) PermitHelper.OnNewItemCreated(round);
            Rename(round);
        }

        /// <summary>"10mm Ammunition (Incendiary, AP)". SavedTextsPatch calls it again after a load.</summary>
        public static void Rename(GameItem round)
        {
            if (!IsRound(round)) return;
            List<string> traits = TraitsOf(round);
            string plain = Gsx.L(round.identifier + "_name");
            round.name = traits.Count == 0 ? plain
                : Gsx.L("chem_round_named", plain, string.Join(Gsx.L("chem_trait_join"), traits.Select(t => Gsx.L("chem_trait_" + t))));
        }

        // ---- tooltips -----------------------------------------------------------------------------

        public static void Register()
        {
            ModHook.OnCreateTooltipLate += AddTooltip;
            ModHook.OnGenerateCustomerNormal += MaybeAddBuyer;
        }

        public static void Unregister()
        {
            ModHook.OnCreateTooltipLate -= AddTooltip;
            ModHook.OnGenerateCustomerNormal -= MaybeAddBuyer;
        }

        private static void AddTooltip(RichTextBuilder builder, GameItem item)
        {
            try
            {
                if (builder == null || item == null) return;
                if (item.identifier == CAPSULE) CapsuleLines(builder, item);
                else if (IsRound(item))
                {
                    int n = TraitsOf(item).Count;
                    builder.AddLine(Gsx.L(n >= MAX_TRAITS || TraitsOf(item).Any(t => Find(t).alone) ? "chem_round_full" : "chem_round_room"),
                        color: RenderHandler.ColorPalette.LightCyan);
                }
                // only the player's own containers: the game hides what others hold
                else if (GeneralHelper.IsItemOwned(item) && MixTrait(item) is Trait t && StoreHasEmptyCapsule())
                {
                    builder.AddLine(Gsx.L("chem_container_line", Gsx.L("chem_trait_" + t.id)), color: RenderHandler.ColorPalette.LightCyan);
                }
            }
            catch (Exception e) { PatchGuard.Fail("ChemAmmo.AddTooltip", e); }
        }

        private static void CapsuleLines(RichTextBuilder builder, GameItem capsule)
        {
            string charge = ChargeOf(capsule);
            if (charge == null)
            {
                builder.AddLine(Gsx.L("chem_capsule_empty"), color: RenderHandler.ColorPalette.LightCyan);
                return;
            }
            builder.AddLine(Gsx.L("chem_capsule_charged", Gsx.L("chem_trait_" + charge), DosesOf(capsule)), color: RenderHandler.ColorPalette.LightCyan);
            List<string> clash = TRAITS.Where(t => t.id != charge && Incompatible(t.id, charge)).Select(t => Gsx.L("chem_trait_" + t.id)).ToList();
            if (clash.Count > 0)
                builder.AddLine(Gsx.L("chem_capsule_clash", string.Join(Gsx.L("chem_trait_join"), clash)), color: RenderHandler.ColorPalette.LightRed);
        }

        private static bool StoreHasEmptyCapsule()
        {
            EmporiumEntry store = EmporiumEntry.Instance;
            return store != null && store.GetAllOwnedItems().Any(i => i != null && i.identifier == CAPSULE && ChargeOf(i) == null);
        }

        // ---- the buyer ----------------------------------------------------------------------------

        public const int BUYER_MIN_DAY = 3;
        public const int BUYER_MIN_ROUNDS = 3;     // chemical rounds owned
        public const int BUYER_CHANCE = 30;        // % a day
        public const int BUYER_PREMIUM = 15;       // % on rounds with his trait
        private const string KEY_BUYER_DAY = "chem_buyer_day";
        private const string PREMIUM_CATEGORY = "gsx_chem_premium";

        private static void MaybeAddBuyer(StoreClientManager manager)
        {
            try
            {
                int day = StoreStation.GetDayCounter();
                if (manager == null || day < BUYER_MIN_DAY || ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_BUYER_DAY, -1) == day) return;
                ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_BUYER_DAY, day);
                string trait = PickWanted();
                if (trait == null || !RNG.Roll(BUYER_CHANCE)) return;
                manager.AddClient(CreateBuyer(trait));
                Gsx.Log.Log("Chemical ammo buyer comes today (" + trait + ").");
            }
            catch (Exception e) { PatchGuard.Fail("ChemAmmo.MaybeAddBuyer", e); }
        }

        /// <summary>A trait the player has on enough rounds, weighted by count; null under the minimum.</summary>
        public static string PickWanted()
        {
            if (EmporiumEntry.Instance == null) return null;
            var counts = new Dictionary<string, int>();
            int rounds = 0;
            foreach (GameItem item in EmporiumEntry.Instance.GetAllOwnedItems())
            {
                if (!IsRound(item)) continue;
                rounds++;
                foreach (string t in TraitsOf(item)) counts[t] = counts.TryGetValue(t, out int n) ? n + 1 : 1;
            }
            if (rounds < BUYER_MIN_ROUNDS || counts.Count == 0) return null;
            return Gsx.Pick(counts.Select(p => (p.Key, p.Value)).ToList());
        }

        public static StoreClient CreateBuyer(string trait)
        {
            StoreClient client = new StoreClient();
            client.identifier = BUYER_ID;
            switch (trait)
            {
                case "incendiary":
                    client.displayName = LocHelper.GetLocalizedClientName("name_revolution_raider");
                    client.spriteName = SpriteDict.GetRandomRevSpriteName();
                    StoreClientFactionSetup.InitRev(client);
                    break;
                // faction only, as the game's hitman (StoreClientListMorning): the LOWER_LEVEL_CITIZEN tag
                // makes 35% of them refuse all contraband (StoreClient.CompleteClientCreation)
                case "toxic":
                    client.displayName = LocHelper.GetLocalizedClientName("name_hitman");
                    client.spriteName = SpriteDict.GetRandomMercSpriteName();
                    client.clientFaction = "FACTION_UPPER_LEVEL";
                    break;
                case "tranquilizer":
                    client.displayName = LocHelper.GetLocalizedClientName("name_shopping_mercenary");
                    client.spriteName = SpriteDict.GetRandomShadySpriteName();
                    StoreClientFactionSetup.InitBlackMarket(client);
                    break;
                default:   // corrosive
                    client.displayName = LocHelper.GetLocalizedClientName("name_black_market_thug");
                    client.spriteName = SpriteDict.GetRandomShadySpriteName();
                    StoreClientFactionSetup.InitBlackMarket(client);
                    break;
            }
            client.SetBudget(150 + RNG.GetRandomInt(0, 100) + StoreStation.GetDayCounter() * 2);
            client.AddBasicCheck();
            client.clientIntent = StoreClient.ClientIntent.BUY;
            string label = Gsx.L("chem_trait_" + trait);
            client.mainDialogue.SetText(client.displayName, Gsx.L("chem_buyer_greeting_" + trait))
                .NextDialogue()
                .SetText(client.displayName, Gsx.L("chem_buyer_budget", client.GetBudget(), label))
                .SetEndAction(Gsx.EndConversation);
            client.willAcceptItem = (GameItem item) => Wants(item, trait);
            client.clientBuyingTagList.Add("AMMUNITION");
            client.onItemAddedToCounters += item => AddPremium(item, trait);
            client.onItemAddedToWeighted = delegate (GameItem item)
            {
                try
                {
                    if (DialogUIManager.Instance == null) return;
                    Dialogue dialogue = new Dialogue();
                    dialogue.SetText(client.displayName, Gsx.L(Wants(item, trait) ? "chem_buyer_right" : "chem_buyer_wrong", label));
                    DialogUIManager.Instance.StartDialogue(dialogue);
                }
                catch (Exception e) { PatchGuard.Fail("ChemAmmo.BuyerLine", e); }
            };
            client.AddBasicDialog();
            client.CompleteClientCreation();
            return client;
        }

        /// <summary>A round with his trait, or one of our ammo cases holding only such rounds.</summary>
        private static bool Wants(GameItem item, string trait)
        {
            try
            {
                if (item == null) return false;
                if (IsRound(item)) return TraitsOf(item).Contains(trait);
                if (!AmmoCase.IsCase(item)) return false;
                List<GameItem> inside = GraphUtils.FindAllChildrenType<GameItem>(item).Where(i => i != null && i != item).ToList();
                return inside.Count > 0 && inside.All(i => IsRound(i) && TraitsOf(i).Contains(trait));
            }
            catch (Exception e) { PatchGuard.Fail("ChemAmmo.Wants", e); return false; }
        }

        /// <summary>One premium per round (ClientTemporary: the game drops it when the item leaves the client area).</summary>
        private static void AddPremium(GameItem item, string trait)
        {
            try
            {
                if (!GeneralHelper.IsItemOwned(item) || !IsRound(item) || !TraitsOf(item).Contains(trait)) return;
                if (item.FindItemFeatureByCategory(PREMIUM_CATEGORY) != null) return;
                string label = Gsx.L("chem_buyer_premium");
                ItemFeature feature = new ItemFeature(ItemFeature.FeatureType.ClientTemporary)
                {
                    identifier = PREMIUM_CATEGORY,
                    category = PREMIUM_CATEGORY,
                    valueStage = ItemFeature.ValueStage.Market,
                    isFeatureMatch = true,
                };
                feature.SetPublicDisplay(label);
                feature.SetActualDisplay(label);
                feature.SetPreExposedValueMod(BUYER_PREMIUM);
                item.AddItemFeature(feature);
            }
            catch (Exception e) { PatchGuard.Fail("ChemAmmo.AddPremium", e); }
        }
    }
}

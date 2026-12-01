using System;
using System.Collections.Generic;
using System.Linq;

namespace GunsmithExpansion
{
    /// <summary>
    /// Explosives from the chemistry trade and the printer.
    ///  - Charge mold (tool): dropped on a dry liquid container holding reducer (restricted chemical supplies)
    ///    and acid (common ones), it casts raw charges. Same wiring as the filament die (ChemFilament): delegates of
    ///    our own item, liquid parts lowered like the game's reactions. The two liquids do not react together
    ///    (ChemicalHelper.HandleTemperatureReaction: only Nomore and methylol use the reducer).
    ///  - Two printer chips: raw charges + electronic parts + filament into our improvised charge, or into the game's
    ///    own plastic explosive (c4, created by its id).
    ///  - Outlets: the game's WEAPON / MUNITION buyers, and from Vex's contract III her orders: a buyer she sends for a
    ///    few explosives, paying more, whose purchases add to the Security file.
    /// No liquid, reaction or machine recipe is added to the game.
    /// </summary>
    internal static class Explosives
    {
        public const string MOLD = "gsx_charge_mold";
        public const string RAW = "gsx_raw_charge";
        public const string CHARGE = "gsx_improvised_charge";
        public const string C4 = "c4";   // the game's Plastic Explosive (ExplosiveItemDirectory.C4Breaching)
        public const string CHIP_CHARGE = "gsx_chip_improvised_charge";
        public const string CHIP_C4 = "gsx_chip_c4";
        public const string BUYER_ID = Gsx.MOD_ID + ".explosives_order";

        public const long MOLD_VALUE = 100;
        public const long RAW_VALUE = 10;
        public const long CHARGE_VALUE = 70;
        public const int RAW_CONTRABAND = 2;
        public const int CHARGE_CONTRABAND = 2;   // like the game's grenades; the C-4 is 3

        public const string REDUCER = "reducing_agent";
        public const string ACID = "acid";

        // Per raw charge, in the game's liquid unit (1000 = 1 ml).
        public const int REDUCER_PER_RAW = 25000;
        public const int ACID_PER_RAW = 10000;

        private sealed class Chip
        {
            public string id, output;
            public (string id, int count)[] input;
            public int count, progress, value;
        }

        // Output 2.5-3.5x its material (raw charge 10, electronic parts 33, filament 12), at least 2 per print.
        private static readonly Chip[] Chips =
        {
            new Chip { id = CHIP_CHARGE, output = CHARGE, input = new[] { (RAW, 3), ("common_electronic", 1), ("printer_plastic", 1) }, count = 3, progress = 24, value = 380 },
            new Chip { id = CHIP_C4, output = C4, input = new[] { (RAW, 6), ("common_electronic", 2), ("printer_plastic", 2) }, count = 2, progress = 48, value = 600 },
        };

        public static IEnumerable<string> ChipIds() => Chips.Select(c => c.id);

        public static bool IsExplosive(GameItem item) => item != null && (item.identifier == CHARGE || item.identifier == C4
            || item.identifier == ProbablyNuclear.MINIBOMB && ProbablyNuclear.Enabled);

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(MOLD, CreateMold);
            dir.Add(RAW, CreateRaw);
            dir.Add(CHARGE, CreateCharge);
            foreach (Chip c in Chips)
            {
                Chip spec = c;
                dir.Add(spec.id, () => CreateChip(spec));
            }
        }

        public static void Register()
        {
            ModHook.OnCreateTooltipLate += AddContainerLine;
            ModHook.OnHandlingNightlyServicesLate += PlanOrder;
            ModHook.OnGenerateCustomerNormal += AddOrderBuyer;
        }

        public static void Unregister()
        {
            ModHook.OnCreateTooltipLate -= AddContainerLine;
            ModHook.OnHandlingNightlyServicesLate -= PlanOrder;
            ModHook.OnGenerateCustomerNormal -= AddOrderBuyer;
        }

        // ---- items --------------------------------------------------------------------------------

        private static GameItem CreateMold()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(MOLD).SetSpriteAndShapeFromMod(Gsx.MOD_ID, MOLD);
            item.name = Gsx.L(MOLD + "_name");
            item.shortDescription = Gsx.L(MOLD + "_desc");
            item.SetValue(MOLD_VALUE);
            item.SetGameItemType("TOOL");
            // Same wiring as the game's soluble items (ChemicalHelper.InitChemItem): owned mold on an owned container.
            item.maySelectSlotItemFunc = (GameItem s, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(s);
            item.canSelectSlotItemFunc = (GameItem s, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(s);
            item.mayThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(item.mayThisTargetItemFunc, (Func<GameItem, GameItem, bool>)IsContainer);
            item.canThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(item.canThisTargetItemFunc, (Func<GameItem, GameItem, bool>)CanCast);
            item.onThisTargetItemFunc = (Action<GameItem, GameItem>)Delegate.Combine(item.onThisTargetItemFunc, (Action<GameItem, GameItem>)Cast);
            return item;
        }

        private static GameItem CreateRaw()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(RAW).SetSpriteAndShapeFromMod(Gsx.MOD_ID, RAW);
            item.name = Gsx.L(RAW + "_name");
            item.shortDescription = Gsx.L(RAW + "_desc");
            item.SetValue(RAW_VALUE);
            item.SetType("MATERIAL_TAG");
            item.SetGameItemType("MATERIAL");
            ContrabandHelper.InitContrabandItem(item, RAW_CONTRABAND);
            return item;
        }

        // Typed like the game's explosives (ExplosiveItemDirectory): WEAPON + MUNITION, no ability, no raid use.
        private static GameItem CreateCharge()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(CHARGE).SetSpriteAndShapeFromMod(Gsx.MOD_ID, CHARGE);
            item.name = Gsx.L(CHARGE + "_name");
            item.shortDescription = Gsx.L(CHARGE + "_desc");
            item.SetValue(CHARGE_VALUE);
            item.SetGameItemType("WEAPON");
            item.SetGameItemType("MUNITION");
            ContrabandHelper.InitContrabandItem(item, CHARGE_CONTRABAND);
            return item;
        }

        private static string OutputName(string id) =>
            id == C4 ? LocHelper.GetLocalizedItem("item_c4_name") : Gsx.L(id + "_name");

        private static GameItem CreateChip(Chip spec)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(spec.id).SetSpriteAndShape("Items/items_tool", "printer_chip2");
            chip.name = spec.count > 1
                ? Gsx.L("attachment_chip_count_name", OutputName(spec.output), spec.count)
                : Gsx.L("attachment_chip_name", OutputName(spec.output));
            chip.shortDescription = LocHelper.GetLocalizedItem("item_printer_chip_desc");
            chip.unitValue = spec.value;
            chip.EnableTag("PRINTER_CHIP_TAG");
            MachineProgressHelper.SetAdditionalRequiredItems(chip, spec.input.ToList());
            MachineProgressHelper.InitProgressSourceItem(chip, spec.progress, spec.output, useDefaultTooltip: true, spec.count);
            AudioHelper.InitSmallModule(chip);
            return chip;
        }

        // ---- the mold -----------------------------------------------------------------------------

        private static bool IsContainer(GameItem mold, GameItem target) =>
            mold != null && target != null && mold.identifier == MOLD && Usable(target) && GeneralHelper.IsItemOwned(mold);

        // Wine bottles refuse other items (WineHelper.CanFillBottle); not owned: the game hides what is inside.
        private static bool Usable(GameItem container) =>
            container.IsTag("LIQUID_CONTAINER_TAG") && !container.IsTag("WINE_CONTAINER_TAG") && GeneralHelper.IsItemOwned(container);

        private static bool CanCast(GameItem mold, GameItem target)
        {
            try { return IsContainer(mold, target) && Batch(target) > 0; }
            catch (Exception e) { PatchGuard.Fail("Explosives.CanCast", e); return false; }
        }

        private static int Part(GameItem container, string liquid) =>
            container.GetTagReadonly(Liquid.GetCurrentPartFromId(liquid)).GetInt();

        /// <summary>Raw charges the container can give now: 0 while wet (the game's own test) or short of a liquid.</summary>
        public static int Batch(GameItem container)
        {
            if (container == null || WaterHelper.IsWet(container)) return 0;
            return Math.Min(Part(container, REDUCER) / REDUCER_PER_RAW, Part(container, ACID) / ACID_PER_RAW);
        }

        private static void Cast(GameItem mold, GameItem target)
        {
            try
            {
                if (!IsContainer(mold, target)) return;
                int batch = Batch(target);
                int made = 0;
                while (made < batch && Fits(mold))
                {
                    GraphUtils.EmporiumTryAdd(mold.parentInventory, Gsx.Make(RAW));
                    made++;
                }
                if (made > 0) Take(target, made);
            }
            catch (Exception e) { PatchGuard.Fail("Explosives.Cast", e); }
        }

        /// <summary>One raw charge has a place: the inventories EmporiumTryAdd tries, so nothing is destroyed.</summary>
        private static bool Fits(GameItem mold)
        {
            GameItem probe = Gsx.Make(RAW);
            try
            {
                EmporiumEntry store = EmporiumEntry.Instance;
                return Accepts(mold.parentInventory, probe) || (store != null && (Accepts(store.backInvinvElement, probe)
                    || Accepts(store.invElement, probe) || Accepts(store.showcaseElement, probe) || Accepts(store.frontInvinvElement, probe)));
            }
            finally { probe?.Destroy(); }   // never placed: no "unplaced items" line in the log
        }

        private static bool Accepts(GraphNodeStorage node, GameItem item) => node != null && GraphUtils.CanAccept(node, item);

        private static void Take(GameItem container, int charges)
        {
            Lower(container, REDUCER, charges * REDUCER_PER_RAW);
            Lower(container, ACID, charges * ACID_PER_RAW);
            if (WaterHelper.IsEmpty(container)) WaterFeatureHelper.OnLiquidContainerPourOutOf(container);
            else if (WaterFeatureHelper.GetWaterFeature(container) is ItemFeature feature) WaterFeatureHelper.OnLiquidChanged(container, feature.IsExposed());
            else WaterFeatureHelper.UpdateWaterFeature(container, isExpose: false);
            SpriteHelper.UpdateWaterContainerSprite(container);
        }

        private static void Lower(GameItem container, string liquid, int amount)
        {
            int left = Math.Max(0, Part(container, liquid) - amount);
            container.ModifyTag(Liquid.GetCurrentPartFromId(liquid), state => state.Enable().SetInt(left), skipValidate: true);
        }

        /// <summary>On a container with enough reducer for one raw charge: what the mold would do with it.</summary>
        private static void AddContainerLine(RichTextBuilder builder, GameItem item)
        {
            try
            {
                if (builder == null || item == null || !Usable(item)) return;
                int reducer = Part(item, REDUCER) / REDUCER_PER_RAW;
                if (reducer <= 0) return;
                string line;
                if (WaterHelper.IsWet(item)) line = Gsx.L("gsx_charge_mold_wet", reducer);
                else if (Part(item, ACID) < ACID_PER_RAW) line = Gsx.L("gsx_charge_mold_acid", reducer);
                else line = Gsx.L("gsx_charge_mold_ready", Batch(item));
                builder.AddLine(line, color: RenderHandler.ColorPalette.LightCyan);
            }
            catch (Exception e) { PatchGuard.Fail("Explosives.AddContainerLine", e); }
        }

        // ---- Vex's orders -------------------------------------------------------------------------

        public const int ORDER_TIER = 3;           // Vex's contract III: the end of the game
        public const int ORDER_GAP_DAYS = 5;       // days from one order to the next
        public const int ORDER_CHANCE = 50;        // % a night once due
        public const int ORDER_MIN = 2, ORDER_MAX = 4;   // explosives asked, never more than the store holds
        public const int ORDER_PREMIUM = 30;       // % on what he buys
        // Of the item's value, on top of the game's crime: the game halves a black market buyer's crime
        // (SecData.ApplyCrimeModifier), Vex's orders count in full.
        public const int ORDER_CRIME_PERCENT = 50;
        private const string KEY_DAY = "explo_order_day", KEY_COUNT = "explo_order_count", KEY_ADDED = "explo_order_added";
        private const string PREMIUM_CATEGORY = "gsx_explo_premium";

        private static int GetInt(string key, int def) => ModHelper.GetModDataInt(Gsx.MOD_ID, key, def);
        private static void SetInt(string key, int value) => ModHelper.SetModDataInt(Gsx.MOD_ID, key, value);

        private static List<GameItem> Owned()
        {
            EmporiumEntry store = EmporiumEntry.Instance;
            return store == null ? new List<GameItem>() : store.GetAllOwnedItems().Where(IsExplosive).ToList();
        }

        /// <summary>At night: from contract III, every few days, Vex may send a buyer for tomorrow (night report).</summary>
        private static void PlanOrder()
        {
            try
            {
                if (PlayerStore.Instance == null || Progression.Tier < ORDER_TIER) return;
                int tomorrow = StoreStation.GetDayCounter() + 1;
                int last = GetInt(KEY_DAY, -1000);
                if (last >= tomorrow || tomorrow < last + ORDER_GAP_DAYS) return;
                int owned = Owned().Count;
                if (owned < ORDER_MIN || !RNG.Roll(ORDER_CHANCE)) return;
                int count = Math.Min(owned, RNG.GetRandomInt(ORDER_MIN, ORDER_MAX));
                SetInt(KEY_DAY, tomorrow);
                SetInt(KEY_COUNT, count);
                PlayerStore.Instance.AddNightLog(Gsx.L("explo_order_nightlog", count), Gsx.NIGHTLOG_NOTICE);
            }
            catch (Exception e) { PatchGuard.Fail("Explosives.PlanOrder", e); }
        }

        private static void AddOrderBuyer(StoreClientManager manager)
        {
            try
            {
                int day = StoreStation.GetDayCounter();
                if (manager == null || GetInt(KEY_DAY, -1) != day || GetInt(KEY_ADDED, -1) == day) return;
                SetInt(KEY_ADDED, day);
                manager.AddClient(CreateOrderBuyer(Math.Max(1, GetInt(KEY_COUNT, ORDER_MIN))));
                Gsx.Log.Log("Vex's explosives order comes today.");
            }
            catch (Exception e) { PatchGuard.Fail("Explosives.AddOrderBuyer", e); }
        }

        /// <summary>Counter price with the game's markups (PlayerStore retail and contraband markups).</summary>
        private static int CounterPrice(GameItem item)
        {
            PlayerStore store = PlayerStore.Instance;
            int level = ContrabandHelper.GetContrabandLevel(item);
            int markup = store == null ? 0 : level >= 4 ? store.contrabandMarkupCritial : level == 3 ? store.contrabandMarkupHigh
                : level == 2 ? store.contrabandMarkupMid : level == 1 ? store.contrabandMarkupLow : 0;
            int retail = store == null ? 15 : store.retailMarkup;
            return (int)Math.Ceiling(item.unitValue * (100 + retail + markup) / 100.0);
        }

        /// <summary>Enough for the dearest explosives the store holds, premium included: any order can be filled.</summary>
        private static int Budget(int count)
        {
            List<int> prices = Owned().Select(CounterPrice).OrderByDescending(p => p).Take(count).ToList();
            int sum = prices.Count > 0 ? prices.Sum() : count * (int)CHARGE_VALUE * 2;
            return sum * (100 + ORDER_PREMIUM) / 100 * 11 / 10;
        }

        public static StoreClient CreateOrderBuyer(int count)
        {
            StoreClient client = new StoreClient();
            client.identifier = BUYER_ID;
            client.displayName = Gsx.L("shady_buyer_name", LocHelper.GetLocalizedClientName("name_mercenary"));   // "Mercenary (Vex)"
            client.spriteName = SpriteDict.GetRandomMercSpriteName();
            StoreClientFactionSetup.InitBlackMarket(client);
            client.SetBudget(Budget(count));
            client.AddBasicCheck();
            client.clientIntent = StoreClient.ClientIntent.BUY;
            client.mainDialogue.SetText(client.displayName, Gsx.L("explo_order_hello"))
                .NextDialogue()
                .SetText(client.displayName, Gsx.L("explo_order_budget", count, client.GetBudget()))
                .SetEndAction(Gsx.EndConversation);
            client.willAcceptItem = (GameItem item) => IsExplosive(item);
            // by id: a MUNITION tag would also take grenades or another mod's munitions (StoreClient.IsClientBuyingThisItem)
            client.clientBuyingIdList.Add(CHARGE);
            client.clientBuyingIdList.Add(C4);
            if (ProbablyNuclear.Enabled && ProbablyNuclear.Has(ProbablyNuclear.MINIBOMB)) client.clientBuyingIdList.Add(ProbablyNuclear.MINIBOMB);
            client.onItemAddedToCounters += AddPremium;
            client.onItemAddedToWeighted = delegate (GameItem item)
            {
                try
                {
                    if (DialogUIManager.Instance == null) return;
                    Dialogue dialogue = new Dialogue();
                    dialogue.SetText(client.displayName, Gsx.L(IsExplosive(item) ? "explo_order_right" : "explo_order_wrong"));
                    DialogUIManager.Instance.StartDialogue(dialogue);
                }
                catch (Exception e) { PatchGuard.Fail("Explosives.BuyerLine", e); }
            };
            client.onItemBought += OnSold;   // the client buys from us (onItemSold: a supplier selling to us)
            client.AddBasicDialog();
            client.CompleteClientCreation();
            return client;
        }

        /// <summary>One premium per item (ClientTemporary: the game drops it when the item leaves the client area).</summary>
        private static void AddPremium(GameItem item)
        {
            try
            {
                if (!GeneralHelper.IsItemOwned(item) || !IsExplosive(item)) return;
                if (item.FindItemFeatureByCategory(PREMIUM_CATEGORY) != null) return;
                string label = Gsx.L("explo_order_premium");
                ItemFeature feature = new ItemFeature(ItemFeature.FeatureType.ClientTemporary)
                {
                    identifier = PREMIUM_CATEGORY,
                    category = PREMIUM_CATEGORY,
                    valueStage = ItemFeature.ValueStage.Market,
                    isFeatureMatch = true,
                };
                feature.SetPublicDisplay(label);
                feature.SetActualDisplay(label);
                feature.SetPreExposedValueMod(ORDER_PREMIUM);
                item.AddItemFeature(feature);
            }
            catch (Exception e) { PatchGuard.Fail("Explosives.AddPremium", e); }
        }

        /// <summary>Vex's orders get noticed: weapon trafficking on top of the game's own crime for the sale.</summary>
        private static void OnSold(GameItem item, int amount)
        {
            try
            {
                SecData sec = PlayerStore.Instance?.secData;
                if (sec == null || !IsExplosive(item)) return;
                int crime = (int)(item.unitValue * ORDER_CRIME_PERCENT / 100);
                if (crime > 0) sec.CommitCrime("WEAPON_TRAFFICKING", crime);
            }
            catch (Exception e) { PatchGuard.Fail("Explosives.OnSold", e); }
        }

        // ---- F9 -----------------------------------------------------------------------------------

        /// <summary>A dry 100 ml cylinder ready for 2 raw charges.</summary>
        internal static GameItem DevMix()
        {
            GameItem bottle = Gsx.Make("100ml_cylinder");
            if (bottle == null) return null;
            WaterHelper.AddLiquid(bottle, REDUCER, 2 * REDUCER_PER_RAW);
            WaterHelper.AddLiquid(bottle, ACID, 2 * ACID_PER_RAW);
            return bottle;
        }
    }
}

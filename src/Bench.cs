using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>
    /// Refurbishing bench: a night machine built like the vanilla furnace (MachineFurnace). Each night it raises one
    /// owned gun by one condition step without the repair roll: 2 gun parts per step up to Excellent, then 3 parts + 1
    /// metal ingot for New (vanilla repair never reaches New). With a 10mm caliber kit (Caliber.cs) in the tray and a
    /// .22 gun, the night does the conversion instead. Service-order guns stay on the counter and keep the vanilla repair.
    internal static class Bench
    {
        public const string ID = "gsx_refurb_bench";
        public const int PARTS_PER_STEP = 2;
        public const int PARTS_FOR_NEW = 3;
        public const int INGOTS_FOR_NEW = 1;
        // Cost follows the gun's value so a step never pays back at the counter, counted in gun parts: 1 ingot per started
        // VALUE_PER_INGOT of value, 2 more for New; an ingot stands for 2 parts, a purer one for more, at its value (Perfect
        // 150 = 6 parts, Very High 75 = 3). The tooltip shows it (AddCostLine).
        public const int VALUE_PER_INGOT = 280;
        public const int PARTS_PER_INGOT = 2;
        public const int PARTS_PER_VERY_HIGH = 3;
        public const int PARTS_PER_PERFECT = 6;
        public const int PARTS_EXTRA_NEW = 4;   // = 2 ingots
        private const int MAX_NEED = 9 * PARTS_PER_INGOT;   // 9 ingots fill the tray: never ask for more
        private const int MAX_INGOTS_TRIED = 12;   // the 9x6 tray holds 9

        internal static int PartsOf(GameItem ingot)
        {
            string purity = IngotPurityHelper.GetPurity(ingot);
            if (purity == IngotPurityHelper.INGOT_PURITY_PERFECT) return PARTS_PER_PERFECT;
            return purity == IngotPurityHelper.INGOT_PURITY_VERY_HIGH ? PARTS_PER_VERY_HIGH : PARTS_PER_INGOT;
        }

        internal static int Need(GameItem gun, bool toNew)
        {
            long blocks = System.Math.Max(1L, (gun.unitValue + VALUE_PER_INGOT - 1) / VALUE_PER_INGOT);
            long need = PARTS_PER_STEP * blocks + (toNew ? PARTS_EXTRA_NEW : 0);
            return (int)System.Math.Min(MAX_NEED, need);
        }

        /// <summary>Ingots alone first (keeps the rarer parts): the set that wastes the fewest parts, the least pure on a tie
        /// (ingotParts sorted ascending, from PartsOf); else every ingot plus parts. useIngots: indexes into ingotParts.</summary>
        internal static bool Pay(int need, IList<int> ingotParts, int parts, out List<int> useIngots, out int useParts)
        {
            int n = System.Math.Min(ingotParts.Count, MAX_INGOTS_TRIED), best = (1 << n) - 1, bestSum = int.MaxValue;
            for (int mask = 1; mask < 1 << n; mask++)
            {
                int sum = 0;
                for (int i = 0; i < n; i++) if ((mask >> i & 1) != 0) sum += ingotParts[i];
                if (sum >= need && sum < bestSum) { best = mask; bestSum = sum; }
            }
            useIngots = new List<int>();
            int covered = 0;
            for (int i = 0; i < n; i++) if ((best >> i & 1) != 0) { useIngots.Add(i); covered += ingotParts[i]; }
            useParts = System.Math.Max(0, need - covered);
            return parts >= useParts;
        }

        public static void Register() => ModHook.OnCreateTooltipLate += AddCostLine;
        public static void Unregister() => ModHook.OnCreateTooltipLate -= AddCostLine;

        private static void AddCostLine(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item == null || item.identifier != ID) return;
            if (!(MachineHelper.GetBodyStorage(item, 1) is GameGridInventory gunGrid)) return;
            GameItem gun = GunIn(gunGrid);
            if (gun == null || !gun.IsTag("ADV_GUN_TAG")) return;
            string line;
            if (MachineHelper.GetBodyStorage(item, 2) is GameGridInventory partsGrid
                && GraphUtils.FindAllChildrenType(partsGrid, (GameItem i) => i.identifier == Caliber.KIT).Exists(i => i != null)
                && Caliber.CanConvert(gun))
            {
                line = Gsx.L("bench_desc_caliber");
            }
            else
            {
                ItemFeatureList.EquipmentCondition now = GunFrameHelper.GetCondition(gun);
                if (now == ItemFeatureList.EquipmentCondition.New) line = Gsx.L("bench_cost_done");
                else
                {
                    int need = Need(gun, Next(now) == ItemFeatureList.EquipmentCondition.New);
                    line = Gsx.L("bench_cost", (need + PARTS_PER_INGOT - 1) / PARTS_PER_INGOT, (need + PARTS_PER_PERFECT - 1) / PARTS_PER_PERFECT);
                }
            }
            builder.AddLine(line, color: RenderHandler.ColorPalette.LightCyan);
        }
        private const int POWER = 8;   // same drawn power as the furnace

        private const string TURBO_TAG = "TURBO_BOOST_ELIGIBLE_TAG";
        private const string OLD_MACHINE_TAG = "STANDARD_MACHINE_TAG";
        private const string BAY_STAGE_TAG = "MODULE_UPGRADE_STAGE_INT";

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(ID, CreateBench);
        }

        /// <summary>The gun in the tray. The game's hoppers can sit in it too (HopperHelper.MayBypassGridRules): they are skipped.</summary>
        private static GameItem GunIn(GameInventory gunGrid) =>
            gunGrid?.childItems?.Find(i => i != null && !HopperHelper.IsHopper(i));

        /// <summary>A bench from an older save: drops STANDARD_MACHINE_TAG and gives back the 12x6 gun tray if an expansion kit
        /// already reshaped it (MachineHelper.LoadUpgrade replays the kit's shape at each load). Called by Rebalance on load.</summary>
        internal static bool Migrate(GameItem bench)
        {
            if (bench == null || !bench.IsTag(OLD_MACHINE_TAG)) return false;
            bench.DisableTag(OLD_MACHINE_TAG);
            bench.EnableTag(TURBO_TAG);
            if (bench.GetTagReadonly(BAY_STAGE_TAG).GetInt() > 0
                && MachineHelper.GetBodyStorage(bench, 1) is GameGridInventory gunGrid)
            {
                gunGrid.SetShape(12, 6);
                bench.ModifyTag(BAY_STAGE_TAG, state => state.SetInt(0));
                bench.contentWindow?.Validate();
            }
            return true;
        }

        private static GameItem CreateBench()
        {
            GameSlotInventory battery = new GameSlotInventory();
            GameGridInventory gunGrid = new GameGridInventory(12, 6);
            // gun_part and metal_ingot are 3x2 cells and do not stack: 9x6 holds 9 (the furnace's input size), enough for New
            // (3 parts + 1 ingot) with nights queued ahead.
            GameGridInventory partsGrid = new GameGridInventory(9, 6);
            PixelWindow window = MachineHelper.CreateMachineryWindow(true,
                MachineHelper.PowerPanel(battery),
                MachineHelper.Panel(Gsx.L("bench_label_gun"), gunGrid, "input"),
                MachineHelper.Panel(Gsx.L("bench_label_parts"), partsGrid, "input"));

            gunGrid.mayInventoryAddItemFunc = (GameItem item, GameInventory _) =>
                GunIn(gunGrid) == null
                && item.IsTag("ADV_GUN_TAG")
                && GeneralHelper.IsItemOwned(item)
                && !GunHelper.IsServiceGun(item);
            partsGrid.mayInventoryAddItemFunc = (GameItem item, GameInventory _) =>
                GeneralHelper.IsItemOwned(item)
                && (item.identifier == "gun_part" || item.identifier == "metal_ingot" || item.identifier == Caliber.KIT);

            GameItem bench = ItemDirectory.CreateEmptyItem(ID).SetContentWindow(window).SetSpriteAndShapeFromMod(Gsx.MOD_ID, ID);
            // A gun inside shows lying in the work tray, like the game's blender (MachineBlender). Also run on save load.
            gunGrid.onSlotAddItemEndFunc += (_, inv, _) =>
                bench.SetSpriteAndShapeFromMod(Gsx.MOD_ID, GunIn(inv) != null ? ID + "_b" : ID);
            gunGrid.onSlotRemoveItemEndFunc += (_, inv, _) =>
                bench.SetSpriteAndShapeFromMod(Gsx.MOD_ID, GunIn(inv) != null ? ID + "_b" : ID);
            bench.name = Gsx.L(ID + "_name");
            bench.shortDescription = Gsx.L(ID + "_desc2", PARTS_PER_INGOT, PARTS_PER_VERY_HIGH, PARTS_PER_PERFECT);   // the cost itself: AddCostLine
            bench.unitValue = 300L;
            bench.EnableTag("CONTAINER_TAG");
            // Not STANDARD_MACHINE_TAG: the game's Module Bay Expansion Kit takes any machine with it and reshapes its storage 1
            // (here the gun tray) into a module bay (MachineHelper.ExpandModule). TURBO_BOOST_ELIGIBLE_TAG keeps the turbo
            // booster (MachineTurboBoosterAdv.IsTurboBoostEligible). Older benches: Migrate (Rebalance).
            bench.EnableTag(TURBO_TAG);
            bench.EnableTag("manufacture");
            MachineHelper.SetupBatterySlot(battery, bench);
            MachineryHelper.InitMachinery(bench, POWER);

            bench.onCycleEndSlotItemFunc = (GameItem self, GameInventory _, SlotMarker __) =>
            {
                try
                {
                    Work(self, battery, gunGrid, partsGrid);
                }
                catch (System.Exception e)
                {
                    Gsx.Log.Error("Refurbishing bench: " + e);
                }
            };
            return bench;
        }

        private static void Work(GameItem bench, GameSlotInventory battery, GameGridInventory gunGrid, GameGridInventory partsGrid)
        {
            if (battery.childItem == null) return;
            GameItem gun = GunIn(gunGrid);
            if (gun == null || !gun.IsTag("ADV_GUN_TAG")) return;

            GameItem kit = GraphUtils.FindAllChildrenType(partsGrid, (GameItem i) => i.identifier == Caliber.KIT).Find(i => i != null);
            if (kit != null && Caliber.CanConvert(gun))
            {
                if (!PowerHelper.DrawPowerSource(battery.childItem, MachineryHelper.GetMachinePowerUsage(bench))) return;
                kit.Destroy();
                Caliber.Convert(gun);
                PlayerStore.Instance?.AddNightLog(Gsx.L("bench_nightlog_caliber", gun.GetDisplayName()), Gsx.NIGHTLOG_GOOD);
                return;
            }

            ItemFeatureList.EquipmentCondition now = GunFrameHelper.GetCondition(gun);
            if (now == ItemFeatureList.EquipmentCondition.New) return;
            ItemFeatureList.EquipmentCondition next = Next(now);
            bool toNew = next == ItemFeatureList.EquipmentCondition.New;

            List<GameItem> parts = GraphUtils.FindAllChildrenType(partsGrid, (GameItem i) => i.identifier == "gun_part");
            List<GameItem> ingots = GraphUtils.FindAllChildrenType(partsGrid, (GameItem i) => i.identifier == "metal_ingot");
            ingots.Sort((a, b) => PartsOf(a).CompareTo(PartsOf(b)));
            if (!Pay(Need(gun, toNew), ingots.ConvertAll(PartsOf), parts.Count, out List<int> useIngots, out int needParts)) return;

            if (!PowerHelper.DrawPowerSource(battery.childItem, MachineryHelper.GetMachinePowerUsage(bench))) return;

            for (int i = 0; i < needParts; i++) parts[i].Destroy();
            foreach (int i in useIngots) ingots[i].Destroy();
            GunHelper.SetEquipmentCondition(gun, next);
            PlayerStore.Instance?.AddNightLog(Gsx.L("bench_nightlog", gun.GetDisplayName(), Gsx.L("bench_cond_" + next.ToString().ToLowerInvariant())), Gsx.NIGHTLOG_GOOD);
        }

        private static ItemFeatureList.EquipmentCondition Next(ItemFeatureList.EquipmentCondition c)
        {
            switch (c)
            {
                case ItemFeatureList.EquipmentCondition.Poor: return ItemFeatureList.EquipmentCondition.Fair;
                case ItemFeatureList.EquipmentCondition.Fair: return ItemFeatureList.EquipmentCondition.Good;
                case ItemFeatureList.EquipmentCondition.Good: return ItemFeatureList.EquipmentCondition.Excellent;
                default: return ItemFeatureList.EquipmentCondition.New;
            }
        }
    }
}

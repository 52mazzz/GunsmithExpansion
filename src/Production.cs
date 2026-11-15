using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>
    /// Printer side of the trade: attachment chips; Serial CNC Module (+1 gun frame per print, no extra material,
    /// -50% speed and power); Precision Nozzle (+20% base stats each, max +40%, for guns printed whole in plastic);
    /// Serial Reloading Module (+2 rounds per press print, -30% speed, -50% efficiency; the module grid fits two bars
    /// at most and then no 2x2 module). Sprites are rebuilt from the game's atlases at run time.
    /// </summary>
    internal static class Production
    {
        public const string SERIAL_CNC = "gsx_module_cnc_series";
        public const string NOZZLE = "gsx_module_nozzle";
        public const string SERIAL_CNC_TAG = "GSX_FRAME_BATCH_MODULE_TAG";
        public const string NOZZLE_TAG = "GSX_PLASTIC_QUALITY_MODULE_TAG";
        public const string AMMO_BATCH = "gsx_module_ammo_batch";
        public const string AMMO_BATCH_TAG = "GSX_AMMO_BATCH_MODULE_TAG";
        /// <summary>On the printer: frames of a finished print still waiting for room (FinishPrintingPatch).</summary>
        public const string WAITING_FRAMES_TAG = "GSX_WAITING_FRAMES_INT";
        public const int AMMO_BATCH_ROUNDS = 2;
        public const int NOZZLE_BONUS = 20;
        public const int NOZZLE_MAX_BONUS = 40;

        public static string AttachmentChipId(string modId) => "gsx_modchip_" + modId.Substring("gsx_".Length);

        private sealed class AttachmentChip
        {
            public string mod;           // GunMods id
            public (string id, int count)[] input;
            public int progress, count, value;
            public bool metal;           // needs the Metal Printing Module
        }

        /// <summary>Modelled on the vanilla chips: output worth about 2.5-3.5x the material (scrap 10, filament 12),
        /// like the vanilla silencer (2.2x) and springs (4x).</summary>
        private static readonly AttachmentChip[] Chips =
        {
            new AttachmentChip { mod = GunMods.MATCH_TRIGGER, input = new[] { ("scrap_metal", 4) }, progress = 20, count = 1, value = 250 },
            new AttachmentChip { mod = GunMods.ANGLED_GRIP, input = new[] { ("printer_plastic", 2) }, progress = 20, count = 1, value = 220 },
            new AttachmentChip { mod = GunMods.MUZZLE_BRAKE, input = new[] { ("scrap_metal", 4) }, progress = 24, count = 2, value = 260 },   // 3.5x
            new AttachmentChip { mod = GunMods.FOLDING_STOCK, input = new[] { ("scrap_metal", 3) }, progress = 30, count = 1, value = 300, metal = true },
            // Polymer body from filament, steel spring from scrap, on any printer: 2.5x like the angled grip.
            new AttachmentChip { mod = GunMods.MAG_10_EXT, input = new[] { ("printer_plastic", 2), ("scrap_metal", 1) }, progress = 60, count = 1, value = 350 },
            new AttachmentChip { mod = GunMods.REINFORCED_FRAME, input = new[] { ("scrap_metal", 4) }, progress = 40, count = 1, value = 350, metal = true },
            new AttachmentChip { mod = GunMods.HEAVY_SUPPRESSOR, input = new[] { ("scrap_metal", 5) }, progress = 30, count = 1, value = 400, metal = true },
        };

        public static void RegisterItems(ModItemDirectory dir)
        {
            foreach (AttachmentChip c in Chips)
            {
                AttachmentChip spec = c;
                dir.Add(AttachmentChipId(spec.mod), () => Chip(spec));
            }
            dir.Add(SERIAL_CNC, () => Module(SERIAL_CNC, SERIAL_CNC, 600, -50, -50, SERIAL_CNC_TAG, Gsx.L("module_effect_cnc_series", 1)));
            dir.Add(NOZZLE, () => Module(NOZZLE, "module_black_4", 350, -25, 0, NOZZLE_TAG, Gsx.L("module_effect_nozzle", NOZZLE_BONUS)));
            dir.Add(AMMO_BATCH, () => Module(AMMO_BATCH, AMMO_BATCH, 300, -30, -50, AMMO_BATCH_TAG, Gsx.L("module_effect_ammo_batch", AMMO_BATCH_ROUNDS)));
        }

        private static GameItem Chip(AttachmentChip spec)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(AttachmentChipId(spec.mod))
                .SetSpriteAndShape("Items/items_tool", spec.metal ? "printer_chip4" : "printer_chip2");
            chip.name = Gsx.L("attachment_chip_name", Gsx.L(spec.mod + "_name"));
            chip.shortDescription = LocHelper.GetLocalizedItem("item_printer_chip_desc");
            chip.unitValue = spec.value;
            chip.EnableTag("PRINTER_CHIP_TAG");
            if (spec.input.Length >= 2)
            {
                MachineProgressHelper.SetDualAdditionalRequiredItem(chip, (spec.input[0].id, spec.input[0].count), (spec.input[1].id, spec.input[1].count));
            }
            else
            {
                MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, spec.input[0].id, spec.input[0].count);
            }
            MachineProgressHelper.InitProgressSourceItem(chip, spec.progress, spec.mod, useDefaultTooltip: true, spec.count,
                spec.metal ? Printing.METAL_MODULE_TAG : null);
            AudioHelper.InitSmallModule(chip);
            return chip;
        }

        /// <summary>A printer module, built like the vanilla Melee Batch Module.</summary>
        private static GameItem Module(string id, string sprite, long value, int performance, int efficiency, string tag, string effect)
        {
            GameItem module = sprite.StartsWith("gsx_", System.StringComparison.Ordinal)
                ? ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, sprite)
                : ItemDirectory.CreateEmptyItem(id).SetSpriteAndShape("Items/items_module", sprite);
            module.name = Gsx.L(id + "_name");
            module.shortDescription = Gsx.L(id + "_desc");
            module.unitValue = value;
            module.EnableTag(tag);
            ModuleHelper.InitModuleItem(module, "MODULE_TYPE_PRINTER", performance, efficiency, 0, isShipModule: true, effect);
            AudioHelper.InitSmallModule(module);
            return module;
        }

        public static int CountModules(GameItem printer, string tag)
        {
            int n = 0;
            foreach (GameItem module in MachineHelper.GetModules(printer))
            {
                if (module.IsTag(tag)) n++;
            }
            return n;
        }
    }

    /// <summary>
    /// MachinePrinter.FinishPrinting. Postfix: the Serial Reloading Module's extra rounds go to the tray or, without room,
    /// to the store. Prefix, gun frame prints only when needed (melee, gun parts, other prints and a lone frame that fits
    /// keep the vanilla code): one extra frame per Serial CNC Module. Vanilla never checks the 9 x 5 output tray and drops
    /// a print that does not fit (big frames often do not), so overflow goes to the store (GraphUtils.EmporiumTryAdd) and
    /// the night log says so. With no room anywhere the frames wait in the printer (WAITING_FRAMES_TAG, print not ended,
    /// no new materials) and come out at the next cycle end with room. Otherwise the steps match vanilla for a frame chip.
    /// </summary>
    [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.FinishPrinting), new[] { typeof(GameItem), typeof(GameSlotInventory), typeof(GameGridInventory), typeof(GameGridInventory) })]
    internal static class FinishPrintingPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(FinishPrintingPatch));

        // __runOriginal: false when a prefix (another mod's) already ended this print; nothing is added then.
        private static void Postfix(GameItem item, GameSlotInventory chipInv, GameGridInventory itemInventoryRight, bool __runOriginal)
        {
            GameItem chip = chipInv?.childItem;
            if (!__runOriginal || chip == null || item == null || !Workshop.IsPress(chip.identifier)) return;
            try
            {
                int extra = Production.CountModules(item, Production.AMMO_BATCH_TAG) * Production.AMMO_BATCH_ROUNDS;
                string roundId = chip.GetTagReadonly("PROGRESS_ITEM_TARGET_ITEM_ID_TAG").GetString();
                for (int i = 0; i < extra; i++)
                {
                    GameItem round = DirectoryMaster.Item(roundId);
                    if (round == null) return;
                    if (itemInventoryRight != null && GraphUtils.CanAccept(itemInventoryRight, round))
                    {
                        GraphUtils.TryAcceptAll(itemInventoryRight, round);
                    }
                    else
                    {
                        GraphUtils.EmporiumTryAdd(round);
                    }
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Serial reloading: " + e);
            }
        }

        /// <summary>GetFinishedItem makes real GameItemElements (one GameObject each): unplaced ones are destroyed.</summary>
        private static void DropUnplaced(List<GameItem> frames)
        {
            if (frames == null) return;
            foreach (GameItem frame in frames)
            {
                if (frame != null && frame.parentInventory == null) frame.Destroy();
            }
        }

        private static void ClearWaiting(GameItem printer)
        {
            if (printer == null || printer.GetTagReadonly(Production.WAITING_FRAMES_TAG).GetInt() == 0) return;
            printer.ModifyTag(Production.WAITING_FRAMES_TAG, state => state.SetInt(0));
            printer.DisableTag(Production.WAITING_FRAMES_TAG);
        }

        private static bool Prefix(GameItem item, GameSlotInventory chipInv, GameGridInventory itemInventoryRight, GameGridInventory itemInventoryModule, bool __runOriginal)
        {
            if (!__runOriginal) return false;   // another mod's prefix already ended this print
            GameItem chip = chipInv?.childItem;
            if (chip == null || !chip.IsTag("PRINTER_FRAME_CHIP_TAG")) return true;
            int placed = 0;
            List<GameItem> frames = null;
            try
            {
                string frameId = chip.GetTagReadonly("PROGRESS_ITEM_TARGET_ITEM_ID_TAG").GetString();
                int waitingBefore = item.GetTagReadonly(Production.WAITING_FRAMES_TAG).GetInt();
                frames = waitingBefore > 0 ? new List<GameItem>() : MachineProgressHelper.GetFinishedItem(chip);
                int extra = waitingBefore > 0 ? waitingBefore : Production.CountModules(item, Production.SERIAL_CNC_TAG);
                // Nothing to do (no Serial CNC Module, frame fits): the game's code ends the print, so other patches on it apply.
                if (waitingBefore == 0 && extra == 0 && frames.Count == 1 && frames[0] != null && itemInventoryRight != null
                    && GraphUtils.CanAccept(itemInventoryRight, frames[0]))
                {
                    DropUnplaced(frames);   // the game builds its own, so these were left behind
                    return true;
                }
                for (int i = 0; i < extra; i++)
                {
                    GameItem frame = DirectoryMaster.Item(frameId);
                    if (frame != null) frames.Add(frame);
                }

                int moved = 0, waiting = 0;
                foreach (GameItem frame in frames)
                {
                    if (frame == null) continue;
                    MachinePrinter.HandlePrintedItemQuality(frame, item, itemInventoryModule);
                    // Game output route (tray, hopper, other grids); with no room it destroys the frame, so the mod reprints it.
                    GraphUtils.EmporiumTryAdd(itemInventoryRight ?? EmporiumEntry.Instance.invElement, frame);
                    if (frame.parentInventory == null)
                    {
                        waiting++;
                    }
                    else if (frame.parentInventory != itemInventoryRight)
                    {
                        moved++;
                    }
                    placed++;
                }
                string name = frames.Count > 0 ? frames[0]?.name ?? frameId : frameId;
                if (moved > 0)
                {
                    PlayerStore.Instance?.AddNightLog(Gsx.L("printer_frame_moved", moved, name), Gsx.NIGHTLOG_NOTICE);
                    Gsx.Log.Log(moved + " printed frame(s) did not fit the printer tray and were moved to the store.");
                }
                if (waiting > 0)
                {
                    // The print stays finished but not ended (machine still STATE_WORKING, chip, modules and pouch locked): the game
                    // calls FinishPrinting again at the next cycle end, without taking materials (only taken in STATE_READY).
                    item.ModifyTag(Production.WAITING_FRAMES_TAG, state => state.Enable().SetInt(waiting));
                    int target = item.GetTagReadonly("MACHINE_PROGRESS_TARGET_TAG").GetInt();
                    item.ModifyTag("MACHINE_PROGRESS_CURRENT_TAG", state => state.Enable().SetInt(target));   // gauge stays at 100%
                    PlayerStore.Instance?.AddNightLog(Gsx.L("printer_frame_waiting", waiting, name), Gsx.NIGHTLOG_NOTICE);
                    Gsx.Log.Warning(waiting + " printed frame(s) had no room in the printer tray or the store: kept in the printer.");
                    return false;
                }
                ClearWaiting(item);

                MachineProgressHelper.FinishProgressTypeMachine(item);
                GeneralHelper.UnlockItem(chip);
                MachineHelper.UnlockModuleInv(item);
                item.SetSpriteAndShape("Items/items_tool2", "printer_off");
                return false;
            }
            catch (Exception e)
            {
                // Nothing placed: the vanilla end of print runs. Frames placed: end the cycle here, or vanilla reprints them.
                Gsx.Log.Error("Frame print: " + e);
                ClearWaiting(item);
                if (placed == 0)
                {
                    DropUnplaced(frames);
                    return true;
                }
                MachineProgressHelper.FinishProgressTypeMachine(item);
                GeneralHelper.UnlockItem(chip);
                MachineHelper.UnlockModuleInv(item);
                return false;
            }
        }
    }

    /// <summary>Precision Nozzle: guns printed whole (no frame) get +20% base stats per nozzle, max +40%.</summary>
    [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.HandlePrintedItemQuality), new[] { typeof(GameItem), typeof(GameItem), typeof(GameGridInventory), typeof(bool) })]
    internal static class NozzlePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(NozzlePatch));

        private static void Postfix(GameItem printedItem, GameItem printer, bool rollsCondition)
        {
            try
            {
                if (rollsCondition || printedItem == null || printer == null) return;
                if (!printedItem.IsTag("ADV_GUN_TAG") || printedItem.IsTag("GUN_FRAME_TAG")) return;
                int bonus = Math.Min(Production.NOZZLE_MAX_BONUS, Production.CountModules(printer, Production.NOZZLE_TAG) * Production.NOZZLE_BONUS);
                if (bonus > 0) GunHelper.MultiplyBaseStat(printedItem, bonus);
                // New condition like the game's printed pistol; also refreshes the current stats after the quality bonus.
                if (Overlays.IsModGun(printedItem)) GunHelper.SetEquipmentCondition(printedItem, ItemFeatureList.EquipmentCondition.New);
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(NozzlePatch), e);
            }
        }
    }
}

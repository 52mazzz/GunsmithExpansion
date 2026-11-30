using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>
    /// Printers whose mod ends a print with its own code instead of MachinePrinter.FinishPrinting (Extended 3D Printing:
    /// its premium and industrial printers, and the game's printer while its batch control runs). FinishPrintingPatch
    /// never sees those prints, so the Serial CNC and Serial Reloading Modules added nothing there. Such code ends a print
    /// like the game does: FinishProgressTypeMachine, then GeneralHelper.UnlockItem on the chip. No hook marks the end of
    /// a print, so the chip's unlock is the signal; prints the game's code ends stay with FinishPrintingPatch.
    /// </summary>
    internal static class PrinterCompat
    {
        [ThreadStatic] internal static int gameFinish;   // > 0 inside MachinePrinter.FinishPrinting

        internal static void OnChipUnlocked(GameItem chip)
        {
            GameItem printer = PrinterOf(chip);
            // a cancelled print unlocks its chip while the machine still works; a finished one is back to ready
            if (printer == null || MachineProgressHelper.GetMachineState(printer) != "STATE_READY") return;
            LimitedChip.OnPrinted(chip);
            var tray = MachineHelper.GetBodyStorage(printer, 4) as GameGridInventory;   // the game's output grid
            if (Workshop.IsPress(chip.identifier))
            {
                FinishPrintingPatch.AddRounds(printer, chip, tray);
                return;
            }
            if (!chip.IsTag("PRINTER_FRAME_CHIP_TAG")) return;
            int extra = Production.CountModules(printer, Production.SERIAL_CNC_TAG);
            if (extra <= 0) return;
            string frameId = chip.GetTagReadonly("PROGRESS_ITEM_TARGET_ITEM_ID_TAG").GetString();
            if (string.IsNullOrEmpty(frameId)) return;
            var ids = new List<string>();
            for (int i = 0; i < extra; i++) ids.Add(frameId);
            Production.PlaceFrames(printer, tray, MachineHelper.GetModuleInv(printer), ids);
        }

        /// <summary>The printer holding the chip: in its chip slot, or in a holder fitted to it (a chip rack, an ejector).</summary>
        private static GameItem PrinterOf(GameItem chip)
        {
            GameItem item = chip;
            for (int depth = 0; depth < 3 && item != null; depth++)
            {
                item = item.parentInventory?.GetParentItem();
                if (item != null && item.IsTag("PRINTER_TAG")) return item;
            }
            return null;
        }
    }

    /// <summary>Marks the game's own end of print, first and whatever other prefixes do; the finalizer always clears it.</summary>
    [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.FinishPrinting), new[] { typeof(GameItem), typeof(GameSlotInventory), typeof(GameGridInventory), typeof(GameGridInventory) })]
    internal static class GameFinishMarkPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(GameFinishMarkPatch));

        [HarmonyPriority(Priority.First)]
        private static void Prefix() => PrinterCompat.gameFinish++;

        private static void Finalizer() => PrinterCompat.gameFinish--;
    }

    /// <summary>GeneralHelper.UnlockItem: a printer chip unlocked outside the game's end of print (PrinterCompat).</summary>
    [HarmonyPatch(typeof(GeneralHelper), nameof(GeneralHelper.UnlockItem))]
    internal static class ChipUnlockPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(ChipUnlockPatch));

        private static void Prefix(GameItem gameItem, out bool __state)
        {
            __state = PrinterCompat.gameFinish == 0 && gameItem != null
                && gameItem.IsTag("LOCKED_TAG") && gameItem.IsTag("PRINTER_CHIP_TAG");
        }

        private static void Postfix(GameItem gameItem, bool __state)
        {
            if (!__state) return;
            try
            {
                PrinterCompat.OnChipUnlocked(gameItem);
            }
            catch (Exception e)
            {
                PatchGuard.Fail(nameof(ChipUnlockPatch), e);
            }
        }
    }
}

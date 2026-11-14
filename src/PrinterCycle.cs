using System;

namespace GunsmithExpansion
{
    /// <summary>
    /// What the Chip Pouch and the Autoloader do around the 3D printer's cycle. No hook runs before a printer's cycle, and its
    /// cycle function (onCycleEndSlotItemFunc) stays untouched because other mods (ChipSlotExpansion) read it. We use the printer's onCycleEndEarlySlotItemFunc instead, which the game calls right before the cycle
    /// at night (PlayerStore.EndNight) and for a Turbo Booster, and put things back afterwards. The "printer" factory is wrapped
    /// to fit each printer; grids are found by window panel role, and stay off (logged once) if a game update moves them.
    /// </summary>
    internal static class PrinterCycle
    {
        private const string PRINTER = "printer";
        private static object wrappedDict;   // the factory dictionary we wrapped "printer" in (one per directory instance)
        private static bool warned, movedWarned;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameItem, Parts> fitted =
            new System.Runtime.CompilerServices.ConditionalWeakTable<GameItem, Parts>();

        internal sealed class Parts
        {
            public GameSlotInventory chip, battery;
            public GameGridInventory left, modules;
            public bool pouchOn, loaderOn;
        }

        private sealed class Change
        {
            public Parts parts;
            public GameItem machine;
            public GameItem slotItem;        // what was in the chip slot (the pouch)
            public bool slotChanged;
            public GameItem battery;         // a stalled printer's battery, out of its slot for the cycle
            public bool batteryChanged;
        }

        private static readonly System.Collections.Generic.List<Change> changes = new System.Collections.Generic.List<Change>();

        public static void Register()
        {
            ModHook.OnGameLoadedInit += Apply;   // before a save's printers are made
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnGameLoadedLate += Sweep;
            ModHook.OnShutterOpenedLate += Sweep;    // a printer bought the day before, made by another mod's factory
            ModHook.OnHandlingNightlyServicesLate += BeforeNight;   // printers fitted after the night's Early loop
            ModHook.OnGoingSleepLate += Restore;                    // right after the night's cycles
            ModHook.OnWakingUpEarly += Restore;                     // in case the night stopped half way
        }

        public static void Unregister()
        {
            Restore();
            ModHook.OnGameLoadedInit -= Apply;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnGameLoadedLate -= Sweep;
            ModHook.OnShutterOpenedLate -= Sweep;
            ModHook.OnHandlingNightlyServicesLate -= BeforeNight;
            ModHook.OnGoingSleepLate -= Restore;
            ModHook.OnWakingUpEarly -= Restore;
        }

        private static void OnNewGame(string _) => Apply();

        /// <summary>Wraps the printer factory once per factory dictionary; re-wrapping whenever the chain top is not ours would make chains grow at each load.</summary>
        public static void Apply()
        {
            FurnitureItemDirectory dir = UnityEngine.Object.FindObjectOfType<FurnitureItemDirectory>();
            if (dir?.factoryDictionary == null || !dir.factoryDictionary.TryGetValue(PRINTER, out Func<GameItem> factory))
            {
                // Another mod's Set("printer") moves the entry to its own directory (Directory.Set calls DirectoryMaster.Remove).
                if (!movedWarned && DirectoryMaster.GetFactory<GameItem>(PRINTER) != null)
                    Gsx.Log.Log("Printer cycle: another mod replaced the 3D printer; its printers get the Chip Pouch and the Autoloader at load, when the store opens and before each night.");
                movedWarned = true;
                return;
            }
            if (factory == null || ReferenceEquals(dir.factoryDictionary, wrappedDict)) return;
            wrappedDict = dir.factoryDictionary;
            dir.factoryDictionary[PRINTER] = Gsx.GameFactory(() => Fit(factory()));
        }

        /// <summary>Printers our wrapper did not make (another mod replaced the factory): fitted here at load and before each night.</summary>
        private static void Sweep()
        {
            try
            {
                if (!PlayerStore.HasInstance || EmporiumEntry.Instance == null) return;
                foreach (GameItem item in PlayerStore.Instance.FindAllItem(false))
                {
                    if (item != null && item.identifier == PRINTER && !fitted.TryGetValue(item, out _)) Fit(item);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Printer cycle (sweep): " + e);
            }
        }

        /// <summary>A printer not fitted yet (another mod's factory made it), fitted now (the kit asks before it is used).</summary>
        internal static bool FitNow(GameItem printer)
        {
            if (printer == null || printer.identifier != PRINTER) return false;
            if (!fitted.TryGetValue(printer, out _)) Fit(printer);
            return true;
        }

        private static void BeforeNight()
        {
            Sweep();
            try
            {
                if (!PlayerStore.HasInstance) return;
                foreach (GameItem machine in PlayerStore.Instance.FindAllItem())
                {
                    if (machine == null || !fitted.TryGetValue(machine, out Parts parts)) continue;
                    Prepare(parts, machine);
                    // as late as a hook allows: after the night's services
                    Change change = changes.Find(c => c.machine == machine);
                    if (change != null && !change.batteryChanged) Pull(parts, machine);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Printer cycle (night): " + e);
            }
        }

        /// <summary>Right before a printer's cycle, once until Restore: the pouch's chosen chip takes the slot, a stalled
        /// printer is held, and the Autoloader fills the input grid. At night the pouch and other chips leave the game's
        /// item list (NightFor). Exceptions are caught: the night loop has no try, so one would stop every machine.</summary>
        private static void Prepare(Parts parts, GameItem machine)
        {
            try
            {
                if (parts?.chip == null || machine == null || changes.Exists(c => c.machine == machine)) return;
                if (machine.IsTag(MachineBrokenHelper.BROKEN_MACHINE_TAG)) return;   // a broken printer has no cycle
                bool night = CurrentConverterHelper.isNightCycle;
                var change = new Change { parts = parts, machine = machine, slotItem = parts.chip.childItem };
                changes.Add(change);
                Later.Schedule();
                if (Stalled(machine, change.slotItem != null, night))
                {
                    // No battery, no cycle (MachineHelper.CanPower): nothing drawn, no new print, no progress lost.
                    change.battery = parts.battery?.childItem;
                    change.batteryChanged = change.battery != null && ChipPouch.SetSlot(parts.battery, null);
                    if (change.batteryChanged && night) NightFor(change.battery);   // out of the night's item list now
                    return;
                }
                if (parts.pouchOn && ChipPouch.Is(change.slotItem))
                {
                    GameItem pouch = change.slotItem;
                    ChipPouch.SwapIn(parts.chip, pouch);
                    change.slotChanged = true;
                    if (CurrentConverterHelper.isNightCycle)
                    {
                        GameItem chosen = parts.chip.childItem;
                        NightFor(pouch);
                        foreach (GameItem item in ChipPouch.Contents(pouch)) if (item != chosen) NightFor(item);
                    }
                }
                if (!night) Pull(parts, machine);   // a Turbo Booster: right before its cycle (at night: BeforeNight)
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Printer cycle: " + e);
            }
        }

        /// <summary>The Autoloader's pull, skipped when a hopper sits in the input grid (HopperHelper.RunWindow also feeds it).</summary>
        private static void Pull(Parts parts, GameItem machine)
        {
            try
            {
                if (!parts.loaderOn || parts.left?.childItems == null) return;
                if (parts.left.childItems.Exists(i => i != null && HopperHelper.IsHopper(i))) return;
                Autoloader.BeforeCycle(machine, parts);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Printer cycle (Autoloader): " + e);
            }
        }

        /// <summary>What PlayerStore.EndNight does for each owned item (its cycle loops, after the Early one).</summary>
        private static void NightFor(GameItem item)
        {
            if (item == null || !item.IsTag("IS_OWNED_TAG")) return;
            StolenHelper.UpdateStolenItem(item);
            item.onCycleEndSlotItemFunc?.Invoke(item, item.parentInventory, item.GetIncompleteSlotInInventory());
            item.onCycleEndLateSlotItemFunc?.Invoke(item, item.parentInventory, item.GetIncompleteSlotInInventory());
        }

        /// <summary>Puts back what Prepare changed: the end of the night, or the frame after a daytime cycle (Turbo Booster).</summary>
        internal static void Restore()
        {
            foreach (Change c in changes)
            {
                try
                {
                    if (c.batteryChanged) ChipPouch.SetSlot(c.parts.battery, c.battery);
                    if (c.slotChanged)
                    {
                        ChipPouch.SetSlot(c.parts.chip, c.slotItem);
                        if (ChipPouch.Is(c.slotItem)) ChipPouch.AfterCycle(c.machine, c.slotItem);
                    }
                    ChipPouch.RefreshPicker(c.parts.chip);   // buttons greyed while a print runs, also for a plain chip
                }
                catch (Exception e)
                {
                    Gsx.Log.Error("Printer cycle (put back): " + e);
                }
            }
            changes.Clear();
        }

        /// <summary>Calls Restore next frame (a Turbo Booster cycle runs in the day); at night OnGoingSleepLate restores first.</summary>
        private sealed class Later : UnityEngine.MonoBehaviour
        {
            private static Later instance;
            private bool pending;

            public static void Schedule()
            {
                if (instance == null)
                {
                    var go = new UnityEngine.GameObject("GunsmithExpansion.PrinterCycle");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    instance = go.AddComponent<Later>();
                }
                instance.pending = true;
            }

            private void LateUpdate()
            {
                if (!pending) return;
                pending = false;
                Restore();
            }
        }

        private static GameItem Fit(GameItem printer)
        {
            try
            {
                if (printer == null || fitted.TryGetValue(printer, out _)) return printer;
                // Panel roles are public and still right when another mod wrapped the cycle before us. No reflection into the cycle's
                // closure: the game's scanner flags GetFields on a computed type as "reflection-external".
                var row = printer?.contentWindow?.childElement as MachineryPanelRow;
                var parts = new Parts
                {
                    chip = Inv<GameSlotInventory>(row, "chip"),
                    battery = Inv<GameSlotInventory>(row, "power"),
                    left = Inv<GameGridInventory>(row, "input"),
                    modules = Inv<GameGridInventory>(row, "module"),
                };
                fitted.Add(printer, parts);
                if (parts.chip == null)
                {
                    Warn("the printer's chip slot was not found (game update, or another mod's printer window); Chip Pouch and Autoloader stay off for it.");
                    return printer;
                }
                parts.pouchOn = ChipPouch.Fit(parts.chip);
                if (parts.pouchOn) ChipPouch.AddPicker(printer, parts);
                if (parts.pouchOn) LetRackTakePouch(row);
                parts.loaderOn = parts.left != null && parts.battery != null && parts.modules != null && Autoloader.Fit(printer, parts);
                if (!parts.loaderOn && parts.left == null) Warn("the printer's input grid was not found (game update?); the Autoloader stays off.");
                // set even with both off: the speed guard protects every printer. The cycle function itself is not touched.
                Action<GameItem, GameInventory, SlotMarker> early = printer.onCycleEndEarlySlotItemFunc;
                printer.onCycleEndEarlySlotItemFunc = (GameItem machine, GameInventory inv, SlotMarker slot) =>
                {
                    early?.Invoke(machine, inv, slot);
                    Prepare(parts, machine);
                };
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Printer cycle: " + e);
            }
            return printer;
        }

        private static void Warn(string text)
        {
            if (!warned) Gsx.Log.Error("Printer cycle: " + text);
            warned = true;
        }

        /// <summary>
        /// Vanilla Gun Expansion's chip rack (in the "chip" panel) takes printer chips only, and its arrows move the slot's item
        /// into it: a pouch it refused went wherever the store had room (GraphUtils.EmporiumTryAdd: showcase, front counter).
        /// Its filter is wrapped, not replaced, so it also takes an owned pouch, like a chip.
        /// </summary>
        private static void LetRackTakePouch(MachineryPanelRow row)
        {
            foreach (GraphNodeStorage s in MachineryContainerUtils.Collect(row?.GetPanel("chip")?.content))
            {
                if (!(s is GameGridInventory rack) || rack.identifier != VGE_RACK) continue;
                Func<GameItem, GameInventory, bool> before = rack.mayInventoryAddItemFunc;
                rack.mayInventoryAddItemFunc = (GameItem item, GameInventory inv) =>
                    (ChipPouch.Is(item) && GeneralHelper.IsItemOwned(item)) || before == null || before(item, inv);
            }
        }

        private const string VGE_RACK = "vge_chip_rack";

        /// <summary>The inventory of a window panel (roles "power", "module", "input", "chip", "output"; MachineHelper.WrapInIntake).
        /// A mod may stack its own parts with the game's inventory in the panel (Vanilla Gun Expansion's chip rack): then the first
        /// inventory of that type inside it, as the game collects a panel's storage.</summary>
        private static T Inv<T>(MachineryPanelRow row, string role) where T : GameInventory
        {
            PixelElement content = row?.GetPanel(role)?.content;
            if (content is MachineryIntake intake && intake.content is T inner) return inner;
            if (content is T direct) return direct;
            foreach (GraphNodeStorage s in MachineryContainerUtils.Collect(content))
            {
                if (s is T found) return found;
            }
            return null;
        }

        /// <summary>
        /// Modules can bring the speed to 0 or below (ModuleHelper.ApplyBasicModuleEffect has no floor), and the game's cycle would then lock
        /// the chip and modules for a print that never ends. At that speed Prepare takes the battery out for the cycle so nothing starts, and a
        /// print already stuck (older saves) gets its modules unlocked; it resumes once the speed is back above 0.
        /// </summary>
        private static bool Stalled(GameItem machine, bool hasChip, bool night)
        {
            if (machine == null || machine.GetTagReadonly("CURRENT_PROCESSING_SPEED_TAG").GetInt() > 0) return false;
            string state = MachineProgressHelper.GetMachineState(machine);
            if (state == "STATE_WORKING")
            {
                if (machine.IsTag("LOCKED_WORKING_TAG")) MachineHelper.UnlockModuleInv(machine);
            }
            else if (state != "STATE_READY") return false;
            if (hasChip && night) PlayerStore.Instance?.AddNightLog(Gsx.L("printer_stalled_nightlog"), Gsx.NIGHTLOG_NOTICE);
            return true;
        }

    }
}

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace GunsmithExpansion
{
    /// <summary>
    /// Autoloader Kit: dragged onto a 3D printer like the Storage Bay Expansion Kit onto a bay
    /// (StorageExpansionHelper.CreateKit). At the start of each cycle a fitted printer pulls what its chip still needs
    /// (REQUIRED_ITEM_ID_n / _COUNT_n) from anywhere in the store into its input grid, item by item so ingots keep their
    /// purity. The window panel adds a "Pull materials" button and an auto on/off setting saved on the printer.
    /// No Harmony: PrinterCycle wraps the cycle.
    /// </summary>
    internal static class Autoloader
    {
        public const string KIT_ID = "gsx_autoloader_kit";
        // Above a hopper pair (2 x 100): it reaches the whole store. Kept at 300 so kits already fitted keep their printer value.
        public const long KIT_VALUE = 300;
        public const string TAG = "GSX_AUTOLOADER_BOOL";            // on the printer: kit fitted (saved with it)
        public const string OFF_TAG = "GSX_AUTOLOADER_OFF_BOOL";    // on the printer: auto pull turned off
        internal const string PANEL_ROLE = "gsx_autoloader";

        private sealed class Ui
        {
            public PrinterCycle.Parts parts;
            public MachineryPanel panel;
            public MachineryButton toggle;
            public bool noRow;
            public bool opened;   // the panel joins the window when it is opened, never while a save loads
        }

        private static readonly ConditionalWeakTable<GameItem, Ui> uis = new ConditionalWeakTable<GameItem, Ui>();

        public static void Register()
        {
            ModHook.OnCreateTooltipLate += AddTooltip;
        }

        public static void Unregister()
        {
            ModHook.OnCreateTooltipLate -= AddTooltip;
        }

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(KIT_ID, CreateKit);
        }

        public static bool Has(GameItem printer) => printer != null && printer.IsTag(TAG);

        private static bool IsAuto(GameItem printer) => !printer.IsTag(OFF_TAG);

        private static GameItem CreateKit()
        {
            GameItem kit = ItemDirectory.CreateEmptyItem(KIT_ID).SetSpriteAndShapeFromMod(Gsx.MOD_ID, KIT_ID);
            kit.name = Gsx.L(KIT_ID + "_name");
            kit.shortDescription = Gsx.L(KIT_ID + "_desc");
            kit.flavorText = Gsx.L(KIT_ID + "_flavor");
            kit.unitValue = KIT_VALUE;
            kit.SetGameItemType("TOOL");
            AudioHelper.InitSolidMetal(kit);
            kit.maySelectSlotItemFunc = (GameItem s, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(s);
            kit.canSelectSlotItemFunc = (GameItem s, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(s);
            kit.mayThisTargetItemFunc = (GameItem s, GameItem t) => CanFit(s, t);
            kit.canThisTargetItemFunc = (GameItem s, GameItem t) => CanFit(s, t);
            kit.onThisTargetItemFunc = (GameItem s, GameItem t) => FitKit(t, s);
            return kit;
        }

        private static bool CanFit(GameItem kit, GameItem target) =>
            kit != null && target != null && GeneralHelper.IsItemOwned(kit, target)
            && target.IsTag("PRINTER_TAG") && !Has(target) && (uis.TryGetValue(target, out _) || PrinterCycle.FitNow(target) && uis.TryGetValue(target, out _));

        private static void FitKit(GameItem printer, GameItem kit)
        {
            if (!CanFit(kit, printer)) return;
            printer.EnableTag(TAG);
            printer.unitValue += kit.unitValue;
            kit.Destroy();
            EmporiumAudioPlayer.Instance?.ratchet.Play();
            Refresh(printer);
            if (uis.TryGetValue(printer, out Ui ui)) ChipPouch.RefreshPicker(ui.parts.chip);   // the store's chips appear in the Recipe panel
        }

        /// <summary>Called by PrinterCycle per printer. The panel is added only once the kit is fitted.</summary>
        internal static bool Fit(GameItem printer, PrinterCycle.Parts parts)
        {
            var ui = new Ui { parts = parts };
            uis.AddOrUpdate(printer, ui);
            if (printer.contentWindow != null)
                printer.contentWindow.openCallback = (Action)Delegate.Combine(printer.contentWindow.openCallback, (Action)(() =>
                {
                    ui.opened = true;
                    try { Refresh(printer); }
                    catch (Exception e) { Gsx.Log.Error("Autoloader: " + e); }
                }));
            Action<GameItem> loaded = printer.onLoaded;
            // PlayerStore.DecodeSaveItem calls each onLoaded without a try, so an exception here would load an empty store:
            // ours is caught, the previous handler runs as before.
            printer.onLoaded = (GameItem p) =>
            {
                loaded?.Invoke(p);
                try { Refresh(p); }
                catch (Exception e) { Gsx.Log.Error("Autoloader (load): " + e); }
            };
            Refresh(printer);
            return true;
        }

        private static void AddPanel(GameItem printer, Ui ui)
        {
            if (ui.panel != null || ui.noRow) return;
            try
            {
                if (printer.contentWindow?.childElement is MachineryPanelRow row)
                {
                    var pull = new MachineryButton(Gsx.L("gsx_autoloader_pull"), () => PullNow(printer));
                    pull.SetDescription(Gsx.L("gsx_autoloader_pull_tip"));
                    var toggle = new MachineryButton(ToggleText(true), () => Toggle(printer));
                    toggle.SetDescription(Gsx.L("gsx_autoloader_auto_tip"));
                    MachineryPanel panel = MachineHelper.Panel(Gsx.L("gsx_autoloader_label"), MachineryStack.Vertical(pull, toggle), PANEL_ROLE);
                    row.Add(panel);
                    ui.toggle = toggle;
                    ui.panel = panel;
                    printer.contentWindow?.FixBounds();   // the window grew after the game placed it (PixelWindow.Show)
                }
                else
                {
                    ui.noRow = true;
                    Gsx.Log.Error("Autoloader: the printer window has no panel row (game update?); no buttons, the auto pull still works.");
                }
            }
            catch (Exception e)
            {
                ui.noRow = true;
                Gsx.Log.Error("Autoloader: no window panel (" + e.Message + "); the auto pull still works.");
            }
        }

        private static string ToggleText(bool on) => Gsx.L(on ? "gsx_autoloader_auto_on" : "gsx_autoloader_auto_off");

        private static void Refresh(GameItem printer)
        {
            if (printer == null || !uis.TryGetValue(printer, out Ui ui)) return;
            if (Has(printer) && ui.opened) AddPanel(printer, ui);
            if (ui.panel == null) return;
            ui.toggle.SetText(ToggleText(IsAuto(printer)));
            ui.panel.SetHidden(!Has(printer));
            (printer.contentWindow?.childElement as MachineryPanelRow)?.Validate();
            printer.contentWindow?.Validate();
        }

        private static void Toggle(GameItem printer)
        {
            if (!Has(printer)) return;
            if (IsAuto(printer)) printer.EnableTag(OFF_TAG);
            else printer.DisableTag(OFF_TAG);
            Refresh(printer);
        }

        private static void PullNow(GameItem printer)
        {
            if (!Has(printer) || !uis.TryGetValue(printer, out Ui ui)) return;
            try
            {
                Pull(ui.parts, ChipPouch.ChipIn(ui.parts.chip.childItem));
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Autoloader: " + e);
            }
        }

        /// <summary>Before the game's cycle, only when the printer would start a print now, so materials are drawn once.</summary>
        internal static void BeforeCycle(GameItem printer, PrinterCycle.Parts parts)
        {
            try
            {
                if (!Has(printer) || !IsAuto(printer)) return;
                if (MachineProgressHelper.GetMachineState(printer) != "STATE_READY") return;
                if (!MachineHelper.CanPower(printer, parts.battery)) return;
                GameItem chip = parts.chip.childItem;
                if (chip == null) return;
                PrinterCycle.SyncModuleTags(printer, parts.modules);   // the game does it first in its cycle, before CanStart
                if (!RareMaterials.CanStartBeforeLoading(chip, printer)) return;   // the perfect-ingot tag follows the grid
                Pull(parts, chip);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Autoloader: " + e);
            }
        }

        /// <summary>Moves what the chip still needs into the input grid, all or nothing: nothing if the store lacks any, and
        /// what was moved goes back to its place if the grid cannot take the rest (a half-loaded printer never starts).</summary>
        private static int Pull(PrinterCycle.Parts parts, GameItem chip)
        {
            Dictionary<string, int> need = Missing(chip, parts.left.childItems);
            if (need.Count == 0) return 0;
            var found = new Dictionary<string, List<GameItem>>();
            foreach (GameItem item in StoreItems())
            {
                if (item?.identifier == null || !need.ContainsKey(item.identifier) || !Usable(item)) continue;
                if (!RareMaterials.Counts(chip, item)) continue;   // a high-end chip takes perfect ingots only
                if (!found.TryGetValue(item.identifier, out List<GameItem> list)) found[item.identifier] = list = new List<GameItem>();
                list.Add(item);
            }
            foreach (KeyValuePair<string, int> n in need)
            {
                if (!found.TryGetValue(n.Key, out List<GameItem> list) || list.Count < n.Value) return 0;
            }
            var moved = new List<(GameItem item, GameInventory from)>();
            foreach (KeyValuePair<string, int> n in need)
            {
                int left = n.Value;
                foreach (GameItem item in found[n.Key])
                {
                    if (left <= 0) break;
                    GameInventory from = item.parentInventory;
                    // TryAcceptAll returns what it could not place: 0 = placed.
                    if (!GraphUtils.CanAccept(parts.left, item) || GraphUtils.TryAcceptAll(parts.left, item) > 0 || item.parentInventory != parts.left)
                    {
                        Unpull(parts, moved);
                        return 0;
                    }
                    moved.Add((item, from));
                    left--;
                }
            }
            return moved.Count;
        }

        /// <summary>Puts back what Pull moved; what cannot go back stays in the printer's grid, still the player's.</summary>
        private static void Unpull(PrinterCycle.Parts parts, List<(GameItem item, GameInventory from)> moved)
        {
            foreach (var (item, from) in moved)
            {
                if (item.parentInventory != parts.left) continue;
                if (from == null || GraphUtils.TryAcceptAll(from, item) > 0)
                    Gsx.Log.Warning("Autoloader: " + item.identifier + " stays in the printer (its place is taken).");
            }
        }

        /// <summary>Everything in the store's grids (PlayerStore.FindAllItem windows) and the containers there, but not inside
        /// machines (except their finished output, such as a furnace's ingots), on the showcase, in the trash or in vending
        /// machines (stock for sale or thrown away).</summary>
        internal static IEnumerable<GameItem> StoreItems()
        {
            EmporiumEntry e = EmporiumEntry.Instance;
            if (e == null) yield break;
            foreach (GraphNodeStorage root in new GraphNodeStorage[] { e.frontInvWindow, e.backInvWindow, e.backInvinvElementCounter, e.invWindow })
            {
                foreach (GameItem item in GraphUtils.FindAllChildrenType<GameItem>(root, null, (GameItem c) => !IsMachine(c) && !GeneralHelper.IsItemLocked(c)))
                {
                    yield return item;
                    if (!IsMachine(item) || GeneralHelper.IsItemLocked(item)) continue;
                    List<GameItem> output = PrinterCycle.Inv<GameGridInventory>(item.contentWindow?.childElement as MachineryPanelRow, "output")?.childItems;
                    if (output != null) foreach (GameItem o in output.ToArray()) yield return o;
                }
            }
        }

        // A storage bay with tabs also has a MachineryPanelRow window but is still storage. Type MACHINE catches another
        // mod's machine without STANDARD_MACHINE_TAG (MachineryHelper.InitMachinery sets the type, not the tag).
        private static bool IsMachine(GameItem item) =>
            item.IsTag("STANDARD_MACHINE_TAG")
            || (item.IsGameItemType("MACHINE") && !item.IsGameItemType("STORAGE"))
            || (item.contentWindow?.childElement is MachineryPanelRow && !item.IsGameItemType("STORAGE"))
            // another mod's machine made as a plain container with its own night cycle
            || (item.contentWindow != null && !item.IsGameItemType("STORAGE")
                && (item.onCycleEndSlotItemFunc != null || item.onCycleEndEarlySlotItemFunc != null || item.onCycleEndLateSlotItemFunc != null));

        internal static bool Usable(GameItem item) =>
            item != null && GeneralHelper.IsItemOwned(item) && !GeneralHelper.IsItemLocked(item) && item.MayRemove();

        internal static Dictionary<string, int> Required(GameItem chip)
        {
            var need = new Dictionary<string, int>();
            if (chip == null || !chip.IsTag("PROGRESS_ITEM_USE_ADDITIONAL_ITEMS")) return need;
            int types = chip.IsTag("REQUIRED_ITEM_TYPE_COUNT_TAG") ? chip.GetTagReadonly("REQUIRED_ITEM_TYPE_COUNT_TAG").GetInt() : int.MaxValue;
            for (int i = 0; i < types; i++)
            {
                string idTag = "REQUIRED_ITEM_ID_" + i, countTag = "REQUIRED_ITEM_COUNT_" + i;
                if (!chip.IsTag(idTag) || !chip.IsTag(countTag)) break;
                string id = chip.GetTagReadonly(idTag).GetString();
                need[id] = (need.TryGetValue(id, out int had) ? had : 0) + chip.GetTagReadonly(countTag).GetInt();
            }
            return need;
        }

        /// <summary>The chip's requirements less the items already in the grid (the game counts items, not unitCount).</summary>
        private static Dictionary<string, int> Missing(GameItem chip, List<GameItem> grid)
        {
            Dictionary<string, int> need = Required(chip);
            foreach (GameItem item in grid)
            {
                if (!RareMaterials.Counts(chip, item)) continue;
                if (item?.identifier != null && need.ContainsKey(item.identifier)) need[item.identifier]--;
            }
            var missing = new Dictionary<string, int>();
            foreach (KeyValuePair<string, int> n in need)
            {
                if (n.Value > 0) missing[n.Key] = n.Value;
            }
            return missing;
        }

        private static void AddTooltip(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || !Has(item)) return;
            builder.AddLine(Gsx.L("gsx_autoloader_installed"), color: RenderHandler.ColorPalette.LightCyan);
            builder.AddLine(ToggleText(IsAuto(item)), color: RenderHandler.ColorPalette.LightCyan);
        }
    }
}

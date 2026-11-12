using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace GunsmithExpansion
{
    /// <summary>
    /// A pouch of 3D printer chips (PRINTER_CHIP_TAG) that goes into the printer's chip slot. The printer prints with the
    /// chip chosen by radio buttons under the slot (MachineryRadioList) or by toggling the pouch (not while it prints).
    /// Built like AmmoCase: a plain container, sold with its contents. No hook lets a mod choose the chip the printer
    /// reads (MachinePrinter.Printer: its cycle reads a local), so PrinterCycle (shared with the Autoloader) lets the slot
    /// take the pouch and hold the chosen chip for one call, without Harmony. It relies on the slot's private
    /// "currentItem"; if a game update renames it, the pouch stays a plain pouch (logged).
    /// </summary>
    internal static class ChipPouch
    {
        public const string ID = "gsx_chip_pouch";
        public const int COLS = 4, ROWS = 2;
        public const long VALUE = 25;
        private const string ACTIVE_TAG = "GSX_POUCH_ACTIVE_TAG";   // on the chosen chip (saved with it)

        private static readonly ConditionalWeakTable<GameItem, GameInventory> contents = new ConditionalWeakTable<GameItem, GameInventory>();
        private static readonly FieldInfo SLOT_ITEM = typeof(GameSlotInventory).GetField("currentItem", BindingFlags.Instance | BindingFlags.NonPublic);
        private static bool warned, pickerWarned;

        // ---- the recipe picker: radio buttons in their own printer panel, while a pouch is in it ----
        private const int PER_COLUMN = 4, CAPTION = 16;
        private const string PICKER_ROLE = "gsx_chip_pouch_recipe";
        private const string CRAFTABLE_TAG = "GSX_POUCH_CRAFTABLE_BOOL";   // on the printer: "only craftable" (saved with it)

        private sealed class Picker
        {
            public GameItem printer;
            public PrinterCycle.Parts parts;
            public MachineryPanel panel;              // the mod's own "Recipe" panel
            public MachineryStack area, list;
            public MachineryStack[] columns;
            public MachineryRadioButton filter;
            public readonly MachineryRadioGroup group = new MachineryRadioGroup();
            public readonly List<RecipeButton> buttons = new List<RecipeButton>();
            public readonly List<GameItem> shown = new List<GameItem>();   // the chip of each visible button
            public string state;                      // what it shows now (a refresh that changes nothing is skipped)
            public MachineryPanelRow row;             // the panel joins it with the first pouch: until then the window is the game's
            public bool opened;                       // set only once the player opens the window, never while a save loads
        }

        private sealed class RecipeButton : MachineryRadioButton
        {
            public Picker picker;
            public GameItem chip;
            public override bool HasTooltip() => chip != null;
            public override RichText GetTooltip() => Tooltip(picker, chip);
        }

        private static readonly ConditionalWeakTable<GameSlotInventory, Picker> pickers = new ConditionalWeakTable<GameSlotInventory, Picker>();
        private static readonly ConditionalWeakTable<GameItem, Picker> pickerOf = new ConditionalWeakTable<GameItem, Picker>();   // pouch -> its slot's picker

        public static void Register()
        {
            ModHook.OnCreateTooltipLate += AddChosenLine;
        }

        public static void Unregister()
        {
            ModHook.OnCreateTooltipLate -= AddChosenLine;
        }

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(ID, Create);
            PrinterCycle.Apply();
        }

        public static bool Is(GameItem item) => item != null && item.identifier == ID;

        private static GameItem Create()
        {
            (PixelWindow window, GameInventory inv) = DirectoryUtils.CreateInventoryWindow(COLS, ROWS);
            GameItem pouch = ItemDirectory.CreateEmptyItem(ID).SetContentWindow(window).SetSpriteAndShapeFromMod(Gsx.MOD_ID, ID);
            pouch.name = Gsx.L(ID + "_name");
            pouch.shortDescription = Gsx.L(ID + "_desc", COLS * ROWS);
            pouch.flavorText = Gsx.L(ID + "_flavor");
            pouch.EnableManufacturer("spacer");
            pouch.unitValue = VALUE;
            inv.mayInventoryAddItemFunc = (GameItem item, GameInventory _) =>
                GeneralHelper.IsItemOwned(item) && !item.IsTag("CONTAINER_TAG") && item.IsTag("PRINTER_CHIP_TAG");
            inv.onSlotRemoveItemFunc = (Action<GameItem, GameInventory, SlotMarker>)Delegate.Combine(inv.onSlotRemoveItemFunc,
                (Action<GameItem, GameInventory, SlotMarker>)((GameItem chip, GameInventory _, SlotMarker _) => chip?.DisableTag(ACTIVE_TAG)));
            inv.onSlotAddItemEndFunc += (_, _, _) => RefreshPicker(pouch);
            inv.onSlotRemoveItemEndFunc += (_, _, _) => RefreshPicker(pouch);
            contents.AddOrUpdate(pouch, inv);
            // Toggle, not Activate: a double-click opens a container AND activates it (ItemMouseDoubleClickHandler).
            pouch.mayToggleSlotItemFunc = (GameItem p, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(p) && Chips(p).Count > 1;
            pouch.canToggleSlotItemFunc = (GameItem p, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(p) && Chips(p).Count > 1 && !Busy(p);
            pouch.onToggleSlotItemFunc = (GameItem p, GameInventory _, SlotMarker _) => Next(p);
            return pouch;
        }

        // ---- the chosen chip ------------------------------------------------------------------

        internal static List<GameItem> Contents(GameItem pouch) =>
            pouch != null && contents.TryGetValue(pouch, out GameInventory inv) && inv?.childItems != null ? new List<GameItem>(inv.childItems) : new List<GameItem>();

        private static List<GameItem> Chips(GameItem pouch)
        {
            var list = new List<GameItem>();
            if (pouch == null || !contents.TryGetValue(pouch, out GameInventory inv) || inv?.childItems == null) return list;
            foreach (GameItem item in inv.childItems)
            {
                if (item != null && item.IsTag("PRINTER_CHIP_TAG")) list.Add(item);
            }
            return list;
        }

        /// <summary>The chosen chip, or the first one (then marked); null when empty.</summary>
        private static GameItem Chosen(GameItem pouch, bool mark)
        {
            List<GameItem> chips = Chips(pouch);
            foreach (GameItem chip in chips)
            {
                if (chip.IsTag(ACTIVE_TAG)) return chip;
            }
            if (chips.Count == 0) return null;
            if (mark) chips[0].EnableTag(ACTIVE_TAG);
            return chips[0];
        }

        private static bool Busy(GameItem pouch)
        {
            GameItem chip = Chosen(pouch, false);
            return GeneralHelper.IsItemLocked(pouch) || (chip != null && GeneralHelper.IsItemLocked(chip));
        }

        private static void Next(GameItem pouch)
        {
            List<GameItem> chips = Chips(pouch);
            if (chips.Count < 2 || Busy(pouch)) return;
            GameItem now = Chosen(pouch, true);
            int i = chips.IndexOf(now);
            now.DisableTag(ACTIVE_TAG);
            chips[(i + 1) % chips.Count].EnableTag(ACTIVE_TAG);
            AudioManager.Instance?.Play3("module_insert");   // the printer's own chip sound
            RefreshPicker(pouch);
        }

        private static void AddChosenLine(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || !Is(item)) return;
            GameItem chip = Chosen(item, false);
            builder.AddLine(chip == null ? Gsx.L(ID + "_none") : Gsx.L(ID + "_chosen", chip.name), color: RenderHandler.ColorPalette.LightOrange);
        }

        // ---- the printer (its cycle is wrapped by PrinterCycle.cs) --------------------------------

        /// <summary>The chip slot also takes the pouch. False when the slot's private field is gone (game update).</summary>
        internal static bool Fit(GameSlotInventory chipInv)
        {
            if (SLOT_ITEM == null)
            {
                if (!warned) Gsx.Log.Error("Chip pouch: the printer's chip slot field was not found (game update?); the pouch stays a plain pouch.");
                warned = true;
                return false;
            }
            Func<GameItem, GameInventory, bool> accepts = chipInv.mayInventoryAddItemFunc;
            chipInv.mayInventoryAddItemFunc = (GameItem item, GameInventory inv) =>
                Is(item) ? GeneralHelper.IsItemOwned(item) : accepts == null || accepts(item, inv);
            return true;
        }

        internal static GameItem ChipIn(GameItem slotItem) => Is(slotItem) ? Chosen(slotItem, false) : slotItem;

        internal static void SwapIn(GameSlotInventory chipInv, GameItem pouch) => SLOT_ITEM.SetValue(chipInv, Chosen(pouch, true));

        internal static void SwapBack(GameSlotInventory chipInv, GameItem pouch) => SLOT_ITEM.SetValue(chipInv, pouch);

        /// <summary>Puts any item (or nothing) in the slot without the game's add/remove callbacks (used by PrinterCycle).</summary>
        internal static bool SetSlot(GameSlotInventory chipInv, GameItem item)
        {
            if (SLOT_ITEM == null || chipInv == null) return false;
            SLOT_ITEM.SetValue(chipInv, item);
            return true;
        }

        internal static void AfterCycle(GameItem machine, GameItem pouch)
        {
            bool working = MachineProgressHelper.GetMachineState(machine) == "STATE_WORKING";
            if (working && !GeneralHelper.IsItemLocked(pouch)) GeneralHelper.LockItem(pouch);
            else if (!working && GeneralHelper.IsItemLocked(pouch)) GeneralHelper.UnlockItem(pouch);
        }

        /// <summary>Called by PrinterCycle for each printer: a "Recipe" panel of its own at the end of the row, created the
        /// first time a pouch with chips is in the slot (a printer never given one keeps the game's window), with "Only
        /// craftable" and the radio buttons. The game's chip panel is left as made: other mods read it (ChipSlotExpansion
        /// rebuilds its extra chip slots from it on load).</summary>
        internal static void AddPicker(GameItem printer, PrinterCycle.Parts parts)
        {
            try
            {
                var row = printer.contentWindow?.childElement as MachineryPanelRow;
                if (row == null)
                {
                    if (!pickerWarned) Gsx.Log.Error("Chip pouch: the printer window has no panel row (game update?); no recipe buttons, toggling the pouch still works.");
                    pickerWarned = true;
                    return;
                }
                var p = new Picker { printer = printer, parts = parts, row = row };
                p.filter = new MachineryRadioButton(Gsx.L(ID + "_craftable"), false, (bool on) => SetFilter(p, on));
                p.filter.SetDescription(Gsx.L(ID + "_craftable_tip"));
                p.columns = new[] { Column(), Column() };
                for (int i = 0; i < COLS * ROWS; i++)
                {
                    var button = new RecipeButton { picker = p };
                    p.group.Add(button);
                    p.buttons.Add(button);
                    p.columns[i / PER_COLUMN].Add(button);
                }
                p.group.onChanged = (int i) => Pick(p, i);
                p.list = MachineryStack.Horizontal(p.columns[0], p.columns[1]).SetAlign(MachineryStack.Align.Start);
                p.area = new MachineryStack(vertical: true, gap: 4).SetAlign(MachineryStack.Align.Start);
                p.area.Add(p.filter);
                p.area.Add(p.list);
                // no inventory in it: the save's numbering of the printer's grids (SaveManager, by CollectStorage) is unchanged
                p.panel = MachineHelper.Panel(Gsx.L(ID + "_recipe"), p.area, PICKER_ROLE);
                p.panel.SetHidden(true);
                pickers.AddOrUpdate(parts.chip, p);
                parts.chip.onSlotAddItemEndFunc += (_, _, _) => Refresh(p);
                parts.chip.onSlotRemoveItemEndFunc += (GameItem item, GameInventory _, SlotMarker _) =>
                {
                    if (item != null) pickerOf.Remove(item);
                    Refresh(p);
                };
                if (parts.left != null)
                {
                    parts.left.onSlotAddItemEndFunc += (_, _, _) => RefreshIfFiltered(p);
                    parts.left.onSlotRemoveItemEndFunc += (_, _, _) => RefreshIfFiltered(p);
                }
                // The store changes during the day (cycles run at night): refresh when the window opens, the game's own hook.
                printer.contentWindow.openCallback = (Action)Delegate.Combine(printer.contentWindow.openCallback, (Action)(() => { p.opened = true; Refresh(p, force: true); }));
                Refresh(p);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Chip pouch: no recipe buttons (" + e.Message + ").");
            }
        }

        private static MachineryStack Column() =>
            new MachineryStack(vertical: true, gap: 4).SetAlign(MachineryStack.Align.Start).SetMainAlign(MachineryStack.Align.Start);

        private static void RefreshPicker(GameItem pouch)
        {
            if (pouch != null && pickerOf.TryGetValue(pouch, out Picker p)) Refresh(p, force: true);
        }

        private static void RefreshIfFiltered(Picker p)
        {
            if (p.printer.IsTag(CRAFTABLE_TAG) && Is(p.parts.chip.childItem)) Refresh(p);
        }

        /// <summary>Also after each printer cycle: locks the buttons while a print runs; shows them for a pouch put back by a load.</summary>
        internal static void RefreshPicker(GameSlotInventory chipInv)
        {
            if (chipInv != null && pickers.TryGetValue(chipInv, out Picker p)) Refresh(p);
        }

        private static void Refresh(Picker p, bool force = false)
        {
            try
            {
                GameItem pouch = p.parts.chip.childItem;
                bool on = Is(pouch);
                if (on) pickerOf.AddOrUpdate(pouch, p);
                List<GameItem> chips = on ? Chips(pouch) : new List<GameItem>();
                GameItem chosen = on ? Chosen(pouch, false) : null;
                bool busy = on && Busy(pouch);
                bool only = p.printer.IsTag(CRAFTABLE_TAG);
                Dictionary<string, int> stock = only && chips.Count > 0 ? Stock(p) : null;
                var list = new List<GameItem>();
                foreach (GameItem chip in chips)
                {
                    // "Only craftable": what can be printed now; the chip being printed stays (its materials are already in).
                    if (!only || (busy && chip == chosen) || Craftable(p, chip, stock)) list.Add(chip);
                }
                var key = new System.Text.StringBuilder().Append(on).Append(busy).Append(only).Append(list.IndexOf(chosen)).Append(chips.Count).Append(Gsx.L(ID + "_recipe"));
                foreach (GameItem chip in list) key.Append('|').Append(RuntimeHelpers.GetHashCode(chip));
                if (!force && key.ToString() == p.state) return;
                p.state = key.ToString();
                // Not while a save loads (other mods check the printer's window right after: ChipSlotExpansion)
                if (p.row != null && p.opened && chips.Count > 0)
                {
                    p.row.Add(p.panel);
                    p.row = null;
                    p.printer.contentWindow?.FixBounds();   // the window grew after the game placed it (PixelWindow.Show)
                }
                p.shown.Clear();
                p.shown.AddRange(list);
                for (int i = 0; i < p.buttons.Count; i++)
                {
                    RecipeButton button = p.buttons[i];
                    button.chip = i < list.Count ? list[i] : null;
                    if (button.chip != null)
                    {
                        button.SetText(Caption(button.chip));
                        button.SetDisabled(busy);
                    }
                    button.SetHidden(button.chip == null);
                }
                if (list.IndexOf(chosen) >= 0) p.group.Select(list.IndexOf(chosen));
                else foreach (RecipeButton button in p.buttons) button.SetOn(false, false);   // the chosen chip is filtered out
                p.filter.SetText(Gsx.L(ID + "_craftable"));
                p.filter.SetDescription(Gsx.L(ID + "_craftable_tip"));
                p.filter.SetOn(only);
                p.filter.SetHidden(chips.Count < 2);
                p.columns[1].handler.gameObject.SetActive(list.Count > PER_COLUMN);
                p.list.handler.gameObject.SetActive(list.Count > 0);
                p.area.handler.gameObject.SetActive(chips.Count > 0);
                p.panel.SetLabel(Gsx.L(ID + "_recipe"));
                p.panel.SetHidden(chips.Count == 0);
                if (p.row == null) Relayout(p);   // join our panel only now; until then the game's window stays untouched (a save may be loading)
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Chip pouch: " + e);
            }
        }

        /// <summary>The game's machine window only grows (each panel keeps the largest size it was given), so a changing panel
        /// would make it taller each time: every panel goes back to its own size and the row is laid out again
        /// (MachineryPanelRow.Validate).</summary>
        private static void Relayout(Picker p)
        {
            var row = p.printer.contentWindow?.childElement as MachineryPanelRow;
            if (row == null) return;
            foreach (MachineryPanel panel in row.Panels)
            {
                if (OwnOrGame(panel)) Shrink(panel);
                else panel?.ResizePixels(0, 0);   // the row's Validate gave it our height: give it back, its content untouched
            }
            row.Validate();
            p.printer.contentWindow?.Validate();
        }

        private static readonly string[] ShrinkRoles = { "power", "module", "input", "chip", "output", "note", PICKER_ROLE, Autoloader.PANEL_ROLE };

        private static bool OwnOrGame(MachineryPanel panel) => panel != null && System.Array.IndexOf(ShrinkRoles, panel.role) >= 0;

        private static void Shrink(PixelElement element)
        {
            switch (element)
            {
                case MachineryPanel panel:
                    Shrink(panel.content);
                    panel.ResizePixels(0, 0);
                    break;
                case MachineryStack stack:
                    foreach (PixelElement child in stack.elements) Shrink(child);
                    stack.ResizePixels(0, 0);
                    break;
                case MachineryIntake intake:
                    intake.ResizePixels(0, 0);
                    break;
                case MachineryButton button when button.fillWidth:
                    button.ResizePixels(-1, -1);   // forceWidth back to its own width
                    break;
            }
        }

        private static void SetFilter(Picker p, bool on)
        {
            if (on) p.printer.EnableTag(CRAFTABLE_TAG);
            else p.printer.DisableTag(CRAFTABLE_TAG);
            GameItem pouch = p.parts.chip.childItem;
            if (on && Is(pouch) && !Busy(pouch) && GeneralHelper.IsItemOwned(pouch))
            {
                List<GameItem> chips = Chips(pouch);
                Dictionary<string, int> stock = Stock(p);
                GameItem chosen = Chosen(pouch, false);
                if (chosen == null || !Craftable(p, chosen, stock))
                {
                    GameItem first = chips.Find(chip => Craftable(p, chip, stock));
                    if (first != null) Choose(chips, first);
                }
            }
            Refresh(p, force: true);
        }

        private static void Choose(List<GameItem> chips, GameItem pick)
        {
            foreach (GameItem chip in chips) chip.DisableTag(ACTIVE_TAG);
            pick.EnableTag(ACTIVE_TAG);
            AudioManager.Instance?.Play3("module_insert");
        }

        private static void Pick(Picker p, int i)
        {
            GameItem pouch = p.parts.chip.childItem;
            if (!Is(pouch)) return;
            GameItem pick = i >= 0 && i < p.shown.Count ? p.shown[i] : null;
            List<GameItem> chips = Chips(pouch);
            if (pick != null && chips.Contains(pick) && !Busy(pouch) && GeneralHelper.IsItemOwned(pouch) && !pick.IsTag(ACTIVE_TAG)) Choose(chips, pick);
            Refresh(p, force: true);   // a refused pick goes back to the chosen chip
        }

        /// <summary>What the printer can draw on tonight, per item id: its input grid, plus the store when the Autoloader kit is on.</summary>
        private static Dictionary<string, int> Stock(Picker p)
        {
            var stock = new Dictionary<string, int>();
            if (Autoloader.Has(p.printer) && !p.printer.IsTag(Autoloader.OFF_TAG))
            {
                foreach (GameItem item in Autoloader.StoreItems())
                {
                    if (item?.identifier != null && Autoloader.Usable(item)) stock[item.identifier] = (stock.TryGetValue(item.identifier, out int n) ? n : 0) + 1;
                }
            }
            if (p.parts.left?.childItems != null)
            {
                foreach (GameItem item in p.parts.left.childItems)
                {
                    if (item?.identifier != null) stock[item.identifier] = (stock.TryGetValue(item.identifier, out int n) ? n : 0) + 1;
                }
            }
            if (p.parts.modules != null) MachinePrinter.SyncModuleTags(p.printer, p.parts.modules);   // as the game's cycle does before CanStart
            return stock;
        }

        /// <summary>Printable now: the module it needs (MachineProgressHelper.CanStart) and all its materials in the store or the grid.</summary>
        private static bool Craftable(Picker p, GameItem chip, Dictionary<string, int> stock)
        {
            if (!MachineProgressHelper.CanStart(chip, p.printer)) return false;
            foreach (KeyValuePair<string, int> need in Autoloader.Required(chip))
            {
                if (!stock.TryGetValue(need.Key, out int have) || have < need.Value) return false;
            }
            return true;
        }

        /// <summary>Hover: the chip, then its materials as the game's chip tooltip lists them, with what the store and grid hold.</summary>
        private static RichText Tooltip(Picker p, GameItem chip)
        {
            var builder = new RichTextBuilder();
            if (chip == null) return builder.Build();
            builder.AddLine(chip.name);   // Add alone leaves the next text on the same line
            try
            {
                Dictionary<string, int> stock = Stock(p);
                Dictionary<string, int> required = Autoloader.Required(chip);
                if (required.Count > 0) builder.AddLine(LocHelper.GetLocalizedMechanic("mech_required_items"), color: RenderHandler.ColorPalette.LightYellow);
                foreach (KeyValuePair<string, int> need in required)
                {
                    int have = stock.TryGetValue(need.Key, out int n) ? n : 0;
                    builder.AddLine($"-{GeneralHelper.GetDisplayNameFromID(need.Key)} x{need.Value} " + Gsx.L(ID + "_have", have),
                        color: have >= need.Value ? RenderHandler.ColorPalette.LightGreen : RenderHandler.ColorPalette.LightRed);
                }
                foreach (string tag in MachineProgressHelper.GetRequiredMachineTags(chip))
                {
                    builder.AddLine(LocHelper.GetLocalizedMechanic("mech_machine_required") + " " + MachineProgressHelper.GetMachineTagDisplayName(tag),
                        color: p.printer.IsTag(tag) ? RenderHandler.ColorPalette.LightGreen : RenderHandler.ColorPalette.LightRed);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Chip pouch: " + e.Message);
            }
            return builder.Build();
        }

        /// <summary>What the chip prints ("x2 Makeshift RDS"; a frame chip: its gun's name), cut to fit.</summary>
        private static string Caption(GameItem chip)
        {
            string name = null;
            int count = 1;
            if (chip.IsTag("PROGRESS_ITEM_TARGET_ITEM_ID_TAG"))
            {
                string id = chip.GetTagReadonly("PROGRESS_ITEM_TARGET_ITEM_ID_TAG").GetString();
                // A frame is "<gun>_frame" (the game's handmade_pistol_frame, the mod's Printing.FrameId): the gun's name.
                if (id != null && id.EndsWith("_frame", StringComparison.Ordinal)) name = Named(id.Substring(0, id.Length - "_frame".Length));
                if (name == null && !string.IsNullOrEmpty(id)) name = GeneralHelper.GetDisplayNameFromID(id);   // the game's own name cache
                if (chip.IsTag("PROGRESS_ITEM_TARGET_ITEM_COUNT_TAG")) count = chip.GetTagReadonly("PROGRESS_ITEM_TARGET_ITEM_COUNT_TAG").GetInt();
            }
            if (string.IsNullOrEmpty(name) || name.StartsWith("[")) name = chip.name ?? "?";
            if (count > 1) name = "x" + count + " " + name;
            return name.Length > CAPTION ? name.Substring(0, CAPTION - 1).TrimEnd() + "." : name;
        }

        private static string Named(string id)
        {
            string name = GeneralHelper.GetDisplayNameFromID(id);
            return string.IsNullOrEmpty(name) || name.StartsWith("[") ? null : name;
        }
    }
}

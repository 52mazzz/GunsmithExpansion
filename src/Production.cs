using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>
    /// Printer side of the trade: attachment chips; Serial CNC Module (+1 gun frame per print, no extra material,
    /// -50% speed and power); Precision Nozzle (+20% base stats each, max +40%, for guns printed whole in plastic);
    /// Serial Reloading Module (+1 ammo box per press print and module, -30% speed, -50% efficiency).
    /// Sprites are rebuilt from the game's atlases at run time.
    /// </summary>
    internal static class Production
    {
        public const string SERIAL_CNC = "gsx_module_cnc_series";
        public const string NOZZLE = "gsx_module_nozzle";
        public const string SERIAL_CNC_TAG = "GSX_FRAME_BATCH_MODULE_TAG";
        public const string NOZZLE_TAG = "GSX_PLASTIC_QUALITY_MODULE_TAG";
        public const string AMMO_BATCH = "gsx_module_ammo_batch";
        public const string AMMO_BATCH_TAG = "GSX_AMMO_BATCH_MODULE_TAG";
        /// <summary>On the printer, from older versions: frames of a finished print still waiting for room (FinishPrintingPatch ends that wait).</summary>
        public const string WAITING_FRAMES_TAG = "GSX_WAITING_FRAMES_INT";
        /// <summary>On the printer: extra frames that found no room, "id|quality" (or a bare id from older versions),
        /// joined by ';' (PlaceFrames, DeliverPending).</summary>
        public const string PENDING_FRAMES_TAG = "GSX_PENDING_FRAMES";
        public const int AMMO_BATCH_ROUNDS = 1;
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
        /// like the vanilla silencer (2.2x) and springs (4x). At least 2 parts per print, like the vanilla
        /// silencer and sight (2) and springs (4).</summary>
        private static readonly AttachmentChip[] Chips =
        {
            new AttachmentChip { mod = GunMods.MATCH_TRIGGER, input = new[] { ("metal_ingot", 1), ("scrap_metal", 2) }, progress = 20, count = 2, value = 250 },
            new AttachmentChip { mod = GunMods.ANGLED_GRIP, input = new[] { ("printer_plastic", 4) }, progress = 20, count = 2, value = 220 },
            new AttachmentChip { mod = GunMods.MUZZLE_BRAKE, input = new[] { ("scrap_metal", 4) }, progress = 24, count = 2, value = 260 },   // 3.5x
            new AttachmentChip { mod = GunMods.FOLDING_STOCK, input = new[] { ("metal_ingot", 1), ("scrap_metal", 1) }, progress = 30, count = 2, value = 300, metal = true },
            // Polymer body from filament, steel spring from scrap, on any printer: 2.5x like the angled grip.
            new AttachmentChip { mod = GunMods.MAG_10_EXT, input = new[] { ("printer_plastic", 4), ("scrap_metal", 2) }, progress = 60, count = 2, value = 350 },
            new AttachmentChip { mod = GunMods.REINFORCED_FRAME, input = new[] { ("metal_ingot", 1), ("scrap_metal", 2) }, progress = 40, count = 2, value = 350, metal = true },
            // Two metal ingots (100) for two suppressors worth 320 (3.2x).
            new AttachmentChip { mod = GunMods.HEAVY_SUPPRESSOR, input = new[] { ("metal_ingot", 2) }, progress = 30, count = 2, value = 400, metal = true },
            // An ingot and 3 scrap (80) for two kits worth 180 (2.25x): a converted Guardian-10 (3 filament + half this)
            // costs 76, not less than a Nestfire (ingot + gun part, 75).
            new AttachmentChip { mod = LessLethal.KIT, input = new[] { ("metal_ingot", 1), ("scrap_metal", 3) }, progress = 36, count = 2, value = 275, metal = true },
            // Perfect Purity ingots only (RareMaterials.cs, 150 each): one ingot and a scrap (160) for two liners worth 280
            // (3.5x); one ingot and 4 electronic parts (282) for two sights worth 480 (3.4x).
            new AttachmentChip { mod = GunMods.ALLOY_LINER, input = new[] { ("metal_ingot", 1), ("scrap_metal", 1) }, progress = 60, count = 2, value = 600, metal = true },
            new AttachmentChip { mod = GunMods.BALLISTIC_SIGHT, input = new[] { ("metal_ingot", 1), ("common_electronic", 4) }, progress = 80, count = 2, value = 900 },
            // Impulse weapons (Impulse.cs): output about 3x the material, like the attachment chips.
            new AttachmentChip { mod = Impulse.PROD, input = new[] { ("scrap_metal", 2), ("printer_plastic", 1) }, progress = 20, count = 2, value = 200 },
            new AttachmentChip { mod = Impulse.BATON, input = new[] { ("scrap_metal", 2), ("printer_plastic", 1) }, progress = 30, count = 1, value = 260, metal = true },
            new AttachmentChip { mod = Impulse.PISTOL, input = new[] { ("scrap_metal", 4), ("printer_plastic", 2) }, progress = 50, count = 1, value = 400, metal = true },
            // Parts dropped on a weapon: 2 x 60 from an electronic part (33) and filament or scrap, 2.7-2.8x.
            new AttachmentChip { mod = Impulse.BATTERY, input = new[] { ("common_electronic", 1), ("printer_plastic", 1) }, progress = 30, count = 2, value = 220 },
            new AttachmentChip { mod = Impulse.DELIMITER, input = new[] { ("common_electronic", 1), ("scrap_metal", 1) }, progress = 40, count = 2, value = 260 },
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
            dir.Add(AMMO_BATCH, () => Module(AMMO_BATCH, AMMO_BATCH, 300, -30, -50, AMMO_BATCH_TAG, AmmoBatchEffect()));
        }

        internal static string AmmoBatchEffect() => Gsx.L("module_effect_ammo_batch", AMMO_BATCH_ROUNDS);

        private static GameItem Chip(AttachmentChip spec)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(AttachmentChipId(spec.mod))
                .SetSpriteAndShape("Items/items_tool", spec.metal ? "printer_chip4" : "printer_chip2");
            chip.name = spec.count > 1
                ? Gsx.L("attachment_chip_count_name", Gsx.L(spec.mod + "_name"), spec.count)
                : Gsx.L("attachment_chip_name", Gsx.L(spec.mod + "_name"));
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
            if (spec.mod == GunMods.ALLOY_LINER || spec.mod == GunMods.BALLISTIC_SIGHT)
                MachineProgressHelper.AddRequiredMachineTag(chip, RareMaterials.PERFECT_TAG);
            AudioHelper.InitSmallModule(chip);
            return chip;
        }

        /// <summary>A printer module, built like the vanilla Melee Batch Module.</summary>
        private static GameItem Module(string id, string sprite, long value, int performance, int efficiency, string tag, string effect)
        {
            GameItem module = sprite.StartsWith("gsx_", System.StringComparison.Ordinal)
                ? BarModule(id, sprite)
                : ItemDirectory.CreateEmptyItem(id).SetSpriteAndShape("Items/items_module", sprite);
            module.name = Gsx.L(id + "_name");
            module.shortDescription = Gsx.L(id + "_desc");
            module.unitValue = value;
            module.EnableTag(tag);
            ModuleHelper.InitModuleItem(module, "MODULE_TYPE_PRINTER", performance, efficiency, 0, isShipModule: true, effect);
            AudioHelper.InitSmallModule(module);
            return module;
        }

        /// <summary>The 1 x 4 bar of the game's long modules, which our module sprites are made from.</summary>
        private static GridShape Bar() => new GridShapeBuilder().SetData(new byte[] { 1, 1, 1, 1 }, 1);

        private static bool IsBar(GridShape shape) =>
            shape != null && shape.width == 1 && shape.height == 4
            && shape.GetLocal(0, 0) == 1 && shape.GetLocal(0, 1) == 1 && shape.GetLocal(0, 2) == 1 && shape.GetLocal(0, 3) == 1;

        /// <summary>
        /// A module drawn from a rebuilt sprite. The game reads the shape from the sprite and, when the sprite is not there,
        /// leaves the item 1 x 1, which saves keep. So the bar is set here whatever happens, and the sprite is looked up
        /// by name when drawn (it shows as soon as it is rebuilt).
        /// </summary>
        private static GameItem BarModule(string id, string sprite)
        {
            GameItem module = ItemDirectory.CreateEmptyItem(id);
            LoadedMod mod = Gsx.Mod;
            if (mod != null && !mod.Sprites.ContainsKey(sprite)) SpriteRecipes.TryBuild();
            if (mod != null && mod.Sprites.ContainsKey(sprite))
            {
                module.SetSpriteAndShapeFromMod(Gsx.MOD_ID, sprite);
            }
            else
            {
                module.SetSprite(Gsx.MOD_ID, sprite);
                module.useSpriteFromMod = true;
            }
            module.SetShape(Bar());
            return module;
        }

        public static void Register()
        {
            ModHook.OnGameLoadedLate += RepairShapes;
            ModHook.OnGoingSleepLate += DeliverPending;   // after the night's machine cycles
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedLate -= RepairShapes;
            ModHook.OnGoingSleepLate -= DeliverPending;
        }

        /// <summary>
        /// Saved modules left 1 x 1 (made while their sprite was missing) get their bar back where they lie when the cells
        /// are free. Otherwise, out of a working printer, they go elsewhere in the same grid, then to the store; in a working
        /// printer (module grid locked) or with no room anywhere they stay as they are and are tried again at the next load.
        /// </summary>
        private static void RepairShapes()
        {
            try
            {
                EmporiumEntry store = EmporiumEntry.Instance;
                if (store == null) return;
                var broken = new List<GameItem>();
                foreach (GameItem item in store.GetAllOwnedItems())
                {
                    // its saved "unknown" sprite is already fixed by SavedShapesPatch.FixSprite
                    if (item != null && (item.identifier == SERIAL_CNC || item.identifier == AMMO_BATCH) && !IsBar(item.shape)) broken.Add(item);
                }
                foreach (GameItem item in broken) RepairShape(item, store);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Module shapes: " + e);
            }
        }

        private static void RepairShape(GameItem item, EmporiumEntry store)
        {
            GameInventory inv = item.parentInventory;
            GridShape oldShape = item.shape?.Clone(), oldModified = item.modifiedShape?.Clone();
            bool fits;
            item.shape = Bar();
            try
            {
                fits = inv == null || item.CheckValidShapeState();   // same anchor, rotation and flip
            }
            finally
            {
                item.shape = oldShape;
            }
            if (fits)
            {
                item.SetShape(Bar());
                Gsx.Log.Log("Module " + item.identifier + " given back its 1 x 4 shape in place.");
                return;
            }
            if (!(inv is GameGridInventory) || inv.overrideLockRemove || inv.overrideLockInsert
                || (inv.GetParentItem()?.IsTag("LOCKED_WORKING_TAG") ?? false))   // a print running (MachineHelper.LockModuleInv)
            {
                Gsx.Log.Log("Module " + item.identifier + " keeps its 1 x 1 shape until the next load: no free cells where it lies.");
                return;
            }
            if (!inv.Expel(item)) return;
            try
            {
                item.SetShape(Bar());
                // TryAcceptAll returns what it could not place: 0 = placed.
                foreach (GraphNodeStorage to in new GraphNodeStorage[] { inv, store.backInvinvElement, store.invElement })
                {
                    if (GraphUtils.TryAcceptAll(to, item) == 0 && item.parentInventory != null)
                    {
                        Gsx.Log.Log("Module " + item.identifier + " given back its 1 x 4 shape, moved " + (to == inv ? "within its grid." : "to the store."));
                        return;
                    }
                }
                item.shape = oldShape;   // no room anywhere: back where it was, as it was
                item.modifiedShape = oldModified;
                inv.UncheckedAccept(item);
                Gsx.Log.Log("Module " + item.identifier + " keeps its 1 x 1 shape until the next load: no room for it.");
            }
            catch (Exception e)
            {
                if (item.parentInventory == null)   // never left without a place (lost at the next save)
                {
                    item.shape = oldShape;
                    item.modifiedShape = oldModified;
                    inv.UncheckedAccept(item);
                }
                Gsx.Log.Error("Module " + item.identifier + " shape: " + e);
            }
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

        internal static string FrameName(string frameId)
        {
            GameItem frame = DirectoryMaster.Item(frameId);
            if (frame == null) return frameId;
            string name = frame.name;
            frame.Destroy();
            return name;
        }

        private static List<string> Pending(GameItem printer)
        {
            var ids = new List<string>();
            if (!printer.IsTag(PENDING_FRAMES_TAG)) return ids;
            foreach (string id in (printer.GetTagReadonly(PENDING_FRAMES_TAG).GetString() ?? "").Split(';'))
            {
                if (id.Length > 0) ids.Add(id);
            }
            return ids;
        }

        private static void SetPending(GameItem printer, List<string> ids)
        {
            if (ids.Count == 0)
            {
                if (printer.IsTag(PENDING_FRAMES_TAG)) printer.DisableTag(PENDING_FRAMES_TAG);
                return;
            }
            string joined = string.Join(";", ids);
            printer.ModifyTag(PENDING_FRAMES_TAG, state => state.Enable().SetString(joined));
        }

        /// <summary>
        /// Prints these frames like the game's FinishPrinting (quality, then GraphUtils.EmporiumTryAdd from the tray: hopper,
        /// store grids). One that fits nowhere (the game destroys it) is kept on the printer (PENDING_FRAMES_TAG) and tried
        /// again each night. The night log names frames put in the store and frames kept.
        /// </summary>
        private static string FrameId(string entry) => entry.Split('|')[0];

        // The quality is kept with the frame: the printer's ingots and modules may differ on a later night.
        private static string Entry(string id, GameItem frame) =>
            frame != null && frame.IsTag("GUN_FRAME_PRINT_QUALITY_INT")
                ? id + "|" + frame.GetTagReadonly("GUN_FRAME_PRINT_QUALITY_INT").GetInt() : id;

        internal static void PlaceFrames(GameItem printer, GameGridInventory tray, GameGridInventory modules, List<string> ids)
        {
            var kept = Pending(printer);
            int moved = 0, done = 0;
            string name = null;
            GameItem frame = null;
            try
            {
                for (; done < ids.Count; done++)
                {
                    frame = null;
                    string[] parts = ids[done].Split('|');
                    if (!DirectoryMaster.Has<GameItem>(parts[0])) continue;   // its mod is gone (Item never returns null)
                    frame = DirectoryMaster.Item(parts[0]);
                    name = name ?? frame.name;
                    if (parts.Length > 1 && int.TryParse(parts[1], out int quality)) GunFrameHelper.SetPrintQuality(frame, quality);
                    else MachinePrinter.HandlePrintedItemQuality(frame, printer, modules);
                    GraphUtils.EmporiumTryAdd((GraphNodeStorage)tray ?? EmporiumEntry.Instance.invElement, frame);
                    if (frame.parentInventory == null)
                    {
                        kept.Add(Entry(parts[0], frame));
                    }
                    else if (frame.parentInventory != tray)
                    {
                        moved++;
                    }
                }
            }
            finally
            {
                if (done < ids.Count)
                {
                    // an error stopped the loop: the frame it was on stays kept unless it was placed, and so do the rest
                    if (frame == null || frame.parentInventory == null)
                    {
                        kept.Add(frame == null ? ids[done] : Entry(FrameId(ids[done]), frame));
                        GraphUtils.DestroyIfUnplaced(frame);
                    }
                    for (int i = done + 1; i < ids.Count; i++) kept.Add(ids[i]);
                }
                SetPending(printer, kept);
            }
            if (moved > 0)
            {
                PlayerStore.Instance?.AddNightLog(Gsx.L("printer_frame_moved", moved, name), Gsx.NIGHTLOG_NOTICE);
                Gsx.Log.Log(moved + " printed frame(s) did not fit the printer tray and were moved to the store.");
            }
            if (kept.Count > 0)
            {
                PlayerStore.Instance?.AddNightLog(Gsx.L("printer_frame_waiting", kept.Count, name ?? FrameName(FrameId(kept[0]))), Gsx.NIGHTLOG_NOTICE);
                Gsx.Log.Warning(kept.Count + " printed frame(s) had no room in the printer tray or the store: kept in the printer.");
            }
        }

        /// <summary>Each night, frames kept on a printer go to the store where there is room.</summary>
        private static void DeliverPending()
        {
            try
            {
                if (!PlayerStore.HasInstance || EmporiumEntry.Instance == null) return;
                foreach (GameItem printer in PlayerStore.Instance.FindAllItem(false))
                {
                    if (printer == null || !printer.IsTag(PENDING_FRAMES_TAG)) continue;
                    try
                    {
                        List<string> ids = Pending(printer);
                        printer.DisableTag(PENDING_FRAMES_TAG);
                        PlaceFrames(printer, null, MachineHelper.GetBodyStorage(printer, 1) as GameGridInventory, ids);
                    }
                    catch (Exception e)
                    {
                        Gsx.Log.Error("Kept frames: " + e);   // PlaceFrames saved what is still kept; on to the next printer
                    }
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Kept frames: " + e);
            }
        }
    }

    /// <summary>
    /// MachinePrinter.FinishPrinting. The game's code ends every print, so other mods' patches on it apply. Postfix: the
    /// Serial Reloading Module's extra rounds, the Melee Batch Module's extra Impulse weapons and the Serial CNC Module's extra frames (Production.PlaceFrames).
    /// Prefix, frame prints only: when the frame fits nowhere (the game would destroy it), the print is not ended yet and
    /// is tried again at the next cycle end (no new materials). Also ends a wait saved by an older version
    /// (WAITING_FRAMES_TAG), whose frames the game would print twice.
    /// </summary>
    [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.FinishPrinting), new[] { typeof(GameItem), typeof(GameSlotInventory), typeof(GameGridInventory), typeof(GameGridInventory) })]
    internal static class FinishPrintingPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(FinishPrintingPatch));

        // __runOriginal: false when a prefix (ours or another mod's) did not let this print end; nothing is added then.
        private static void Postfix(GameItem item, GameSlotInventory chipInv, GameGridInventory itemInventoryRight, GameGridInventory itemInventoryModule, bool __runOriginal
            , GameItem __state
            )
        {
            GameItem chip = chipInv?.childItem;            // the chip that printed, taken before any postfix could swap the slot; a cheap copy wears by one print (own try)
            if (__runOriginal) LimitedChip.OnPrinted(__state);
            if (!__runOriginal || chip == null || item == null) return;
            try
            {
                if (!chip.IsTag("PRINTER_FRAME_CHIP_TAG"))
                {
                    AddExtras(item, chip, itemInventoryRight);
                }
                else
                {
                    int extra = Production.CountModules(item, Production.SERIAL_CNC_TAG);
                    if (extra <= 0) return;
                    string frameId = chip.GetTagReadonly("PROGRESS_ITEM_TARGET_ITEM_ID_TAG").GetString();
                    var ids = new List<string>();
                    for (int i = 0; i < extra; i++) ids.Add(frameId);
                    Production.PlaceFrames(item, itemInventoryRight, itemInventoryModule, ids);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Serial print: " + e);
            }
        }

        /// <summary>Copies added by print modules: rounds (Serial Reloading) and Impulse weapons (the game's Melee Batch
        /// Module only counts its own melee chips, PRINTER_MELEE_CHIP_TAG, which would also roll wear on them).</summary>
        internal static void AddExtras(GameItem item, GameItem chip, GameGridInventory tray)
        {
            if (!chip.IsTag("PROGRESS_ITEM_TARGET_ITEM_ID_TAG") || chip.IsTag("PRINTER_MELEE_CHIP_TAG")) return;   // the game counts those
            string id = chip.GetTagReadonly("PROGRESS_ITEM_TARGET_ITEM_ID_TAG").GetString();
            int extra = Workshop.IsPress(chip.identifier) ? Production.CountModules(item, Production.AMMO_BATCH_TAG) * Production.AMMO_BATCH_ROUNDS
                : Array.IndexOf(Impulse.WEAPONS, id) >= 0 ? MachinePrinter.CountMeleeBatchModules(item) * MachinePrinter.MELEE_BATCH_OUTPUT_BONUS : 0;
            if (extra <= 0 || !DirectoryMaster.Has<GameItem>(id)) return;   // its mod is gone (Item never returns null)
            for (int i = 0; i < extra; i++) GraphUtils.EmporiumTryAdd(tray, DirectoryMaster.Item(id));   // as the game places its prints: tray, hopper, counters, store
        }

        private static bool Prefix(GameItem item, GameSlotInventory chipInv, GameGridInventory itemInventoryRight, GameGridInventory itemInventoryModule, bool __runOriginal
            , out GameItem __state
            )
        {
            __state = chipInv?.childItem;
            if (!__runOriginal) return false;   // another mod's prefix already ended this print
            GameItem chip = chipInv?.childItem;
            if (item == null || chip == null || !chip.IsTag("PRINTER_FRAME_CHIP_TAG")) return true;
            string frameId;
            try
            {
                frameId = chip.GetTagReadonly("PROGRESS_ITEM_TARGET_ITEM_ID_TAG").GetString();
                if (item.GetTagReadonly(Production.WAITING_FRAMES_TAG).GetInt() > 0)
                {
                    // ended here in every case: the game's code would print this print's frame a second time
                    try
                    {
                        EndOldWait(item, chip, itemInventoryRight, itemInventoryModule, frameId);
                    }
                    catch (Exception e)
                    {
                        Gsx.Log.Error("Frame print (older wait): " + e);
                    }
                    return false;
                }
                if (HasRoom(itemInventoryRight, frameId)) return true;
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Frame print: " + e);
                return true;
            }
            // No room anywhere: the print stays finished but not ended (machine still STATE_WORKING, chip and modules
            // locked); the game calls FinishPrinting again at the next cycle end, without taking materials.
            try
            {
                int target = item.GetTagReadonly("MACHINE_PROGRESS_TARGET_TAG").GetInt();
                item.ModifyTag("MACHINE_PROGRESS_CURRENT_TAG", state => state.Enable().SetInt(target));   // gauge stays at 100%
                int frames = 1 + Production.CountModules(item, Production.SERIAL_CNC_TAG);
                PlayerStore.Instance?.AddNightLog(Gsx.L("printer_frame_waiting", frames, Production.FrameName(frameId)), Gsx.NIGHTLOG_NOTICE);
                Gsx.Log.Warning("Printed frame had no room in the printer tray or the store: the print waits for the next cycle.");
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Frame print (wait): " + e);
            }
            return false;
        }

        /// <summary>Room for the frame on the game's output route (GraphUtils.EmporiumTryAdd) without placing it.</summary>
        private static bool HasRoom(GameGridInventory tray, string frameId)
        {
            EmporiumEntry e = EmporiumEntry.Instance;
            if (e == null) return true;   // the game decides
            GameItem probe = DirectoryMaster.Item(frameId);
            if (probe == null) return true;
            try
            {
                bool outside = MapUIManager.Instance != null && MapUIManager.Instance.isOutside;
                if (tray != null && (GraphUtils.CanAccept(tray, probe) || (!outside && HopperTakes(tray, probe)))) return true;
                foreach (GraphNodeStorage node in new GraphNodeStorage[] { outside ? e.afterhourWindow : null, e.backInvinvElement, e.invElement, e.showcaseElement, e.frontInvinvElement })
                {
                    if (node != null && GraphUtils.CanAccept(node, probe)) return true;
                }
                return false;
            }
            finally
            {
                probe.Destroy();
            }
        }

        /// <summary>HopperHelper.TryRouteOverflow's test (its filter check is private), without moving the item.</summary>
        private static bool HopperTakes(GameGridInventory tray, GameItem item)
        {
            foreach (GameItem intake in tray.childItems)
            {
                if (!HopperHelper.IsIntake(intake) || !GeneralHelper.IsItemOwned(intake)) continue;
                int mode = HopperHelper.GetFilterMode(intake);
                if (mode != 0 && HopperHelper.GetFilterList(intake).Contains(item.identifier) != (mode == 1)) continue;
                GameInventory outlet = HopperHelper.FindOutlet(intake)?.parentInventory;
                if (outlet != null && outlet != tray && GraphUtils.CanAccept(outlet, item)) return true;
            }
            return false;
        }

        /// <summary>A print an older version kept waiting: its frames (the print's own among them) come out now or are kept
        /// on the printer (PENDING_FRAMES_TAG), and the print ends here.</summary>
        private static void EndOldWait(GameItem item, GameItem chip, GameGridInventory tray, GameGridInventory modules, string frameId)
        {
            int waiting = item.GetTagReadonly(Production.WAITING_FRAMES_TAG).GetInt();
            item.ModifyTag(Production.WAITING_FRAMES_TAG, state => state.SetInt(0));
            item.DisableTag(Production.WAITING_FRAMES_TAG);
            try
            {
                var ids = new List<string>();
                for (int i = 0; i < waiting; i++) ids.Add(frameId);
                Production.PlaceFrames(item, tray, modules, ids);
            }
            finally
            {
                MachineProgressHelper.FinishProgressTypeMachine(item);
                GeneralHelper.UnlockItem(chip);
                MachineHelper.UnlockModuleInv(item);
                item.SetSpriteAndShape("Items/items_tool2", "printer_off");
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
                // High-end frames take Perfect Purity ingots only: their stats already count on it, so the game's ingot
                // bonus (+100, stats x2) is left out; the print modules still count.
                if (printedItem.IsTag("GUN_FRAME_TAG") && RareMaterials.IsRareFrame(printedItem.identifier))
                {
                    GunFrameHelper.SetPrintQuality(printedItem, ModuleHelper.GetAjustedQuality(printer));
                    return;
                }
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

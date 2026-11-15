using System;
using System.Linq;
using System.Runtime.CompilerServices;

namespace GunsmithExpansion
{
    /// <summary>Ammo Case: carry and sell rounds together, built like the game's beer case (ContainerItemDirectory.BeerCase).
    /// Typed AMMUNITION while it holds a round, so the display case counts it and ammo buyers take it; the caliber tag
    /// (AMMO_BOX_CONTENT_CALIBER_TAG) is set only when all rounds share one. Never locks, so searches and contraband checks
    /// see the rounds.</summary>
    internal static class AmmoCase
    {
        public const string ID = "gsx_ammo_case";
        public const int COLS = 5;
        public const int ROWS = 2;
        public const long VALUE = 20;

        /// <summary>Large Ammo Case: 32 rounds in a 5x4-cell sprite, the ratio of the game's beer case (8x4 in 80x64).</summary>
        public const string LARGE_ID = "gsx_ammo_case_large";
        public const int LARGE_COLS = 8;
        public const int LARGE_ROWS = 4;
        public const long LARGE_VALUE = 60;

        private const string AMMUNITION = "AMMUNITION";
        private const string CONTENT_CALIBER_TAG = "AMMO_BOX_CONTENT_CALIBER_TAG";

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(ID, () => Create(ID, COLS, ROWS, VALUE));
            dir.Add(LARGE_ID, () => Create(LARGE_ID, LARGE_COLS, LARGE_ROWS, LARGE_VALUE));
        }

        public static bool IsCase(GameItem item) => item.identifier == ID || item.identifier == LARGE_ID;

        // The game's Gunsmith Storage takes FIREARM / GUN_MOD / AMMUNITION only (ShipSystemDirectory.GunsmithStorageBay): a case
        // went in full but not empty. Its grids' filters are wrapped, not replaced: the game's answer stands, an owned case is added.
        private const string GUN_BAY = "storage_bay_gun";
        private static object wrappedDict;   // the factory dictionary we wrapped the bay in
        private static readonly ConditionalWeakTable<GameInventory, object> fittedGrids = new ConditionalWeakTable<GameInventory, object>();

        public static void Register()
        {
            ModHook.OnGameLoadedInit += WrapBayFactory;   // before a save's bays are made
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnGameLoadedLate += SweepBays;
            ModHook.OnShutterOpenedLate += SweepBays;     // a bay made by another mod's factory
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedInit -= WrapBayFactory;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnGameLoadedLate -= SweepBays;
            ModHook.OnShutterOpenedLate -= SweepBays;
        }

        private static void OnNewGame(string _)
        {
            WrapBayFactory();
            SweepBays();
        }

        private static void WrapBayFactory()
        {
            try
            {
                ShipSystemDirectory dir = UnityEngine.Object.FindObjectOfType<ShipSystemDirectory>();
                if (dir?.factoryDictionary == null || !dir.factoryDictionary.TryGetValue(GUN_BAY, out Func<GameItem> factory)) return;
                if (factory == null || ReferenceEquals(dir.factoryDictionary, wrappedDict)) return;
                wrappedDict = dir.factoryDictionary;
                dir.factoryDictionary[GUN_BAY] = Gsx.GameFactory(() => FitBay(factory()));
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Ammo case (gunsmith storage): " + e);
            }
        }

        private static void SweepBays()
        {
            try
            {
                if (!PlayerStore.HasInstance || EmporiumEntry.Instance == null) return;
                foreach (GameItem item in PlayerStore.Instance.FindAllItem(false))
                    if (item != null && item.identifier == GUN_BAY) FitBay(item);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Ammo case (gunsmith storage sweep): " + e);
            }
        }

        /// <summary>Every grid of the bay, extra tabs included (StorageExpansionHelper copies the first grid's filter to new tabs).</summary>
        private static GameItem FitBay(GameItem bay)
        {
            try
            {
                PixelElement content = bay?.contentWindow?.childElement;
                var nodes = content is MachineryPanelRow row ? row.children : MachineryContainerUtils.Collect(content);
                foreach (GraphNodeStorage node in nodes)
                {
                    if (!(node is GameGridInventory grid) || fittedGrids.TryGetValue(grid, out _)) continue;
                    fittedGrids.Add(grid, null);
                    Func<GameItem, GameInventory, bool> before = grid.mayInventoryAddItemFunc;
                    grid.mayInventoryAddItemFunc = (GameItem item, GameInventory inv) =>
                        before == null
                        || before.InvokeAllReduce(item, inv, InvokeFuncExtensions.BoolReduceOR)
                        || OwnedCaseInOwnedBay(item, inv);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Ammo case (gunsmith storage fit): " + e);
            }
            return bay;
        }

        private static bool filterWarned;

        private static bool OwnedCaseInOwnedBay(GameItem item, GameInventory inv)
        {
            try
            {
                if (item == null || !IsCase(item) || !GeneralHelper.IsItemOwned(item)) return false;
                GameItem bay = inv?.GetParentItem();
                return bay == null || GeneralHelper.IsItemOwned(bay);
            }
            catch (Exception e)
            {
                if (!filterWarned) Gsx.Log.Error("Ammo case (gunsmith storage filter): " + e);
                filterWarned = true;
                return false;
            }
        }

        private static GameItem Create(string id, int cols, int rows, long value)
        {
            (PixelWindow window, GameInventory inv) = DirectoryUtils.CreateInventoryWindow(cols, rows);
            GameItem box = ItemDirectory.CreateEmptyItem(id).SetContentWindow(window).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            box.name = Gsx.L(id + "_name");
            box.shortDescription = Gsx.L(id + "_desc", cols * rows);
            box.flavorText = Gsx.L(id + "_flavor");
            box.EnableManufacturer("spacer");
            box.unitValue = value;
            // Rounds only, the player's own, never another container: like ContainerHelper.AllowOnlyTaggedItem(excludeContainer)
            // plus no other case, since a case holding a round is typed AMMUNITION without CONTAINER_TAG (Refresh) and would nest.
            inv.mayInventoryAddItemFunc = (GameItem item, GameInventory _) =>
                GeneralHelper.IsItemOwned(item)
                && !item.IsTag("CONTAINER_TAG")
                && !IsCase(item)
                && item.IsTag(AMMUNITION);
            // Like the beer case's sprite: refreshed after every add and removal, also when a save loads the rounds back.
            inv.onSlotAddItemEndFunc += (_, parent, _) => Refresh(box, parent);
            inv.onSlotRemoveItemEndFunc += (_, parent, _) => Refresh(box, parent);
            PermitMarkup.Watch(box, inv);
            return box;
        }

        /// <summary>Types the case after its contents: AMMUNITION while it holds a round, plus their shared caliber.</summary>
        private static void Refresh(GameItem box, GameInventory inv)
        {
            var calibers = inv.childItems
                .Where(round => round.IsTag(AMMUNITION))
                .Select(round => round.IsTag("GUN_CALIBER_TAG") ? round.GetTagReadonly("GUN_CALIBER_TAG").GetInt() : 0)
                .Distinct()
                .ToList();
            if (calibers.Count > 0)
            {
                box.SetGameItemType(AMMUNITION);
            }
            else
            {
                box.RemoveGameItemType(AMMUNITION);
            }
            if (calibers.Count == 1 && calibers[0] != 0)
            {
                int caliber = calibers[0];
                box.ModifyTag(CONTENT_CALIBER_TAG, state => state.Enable().SetInt(caliber));
            }
            else
            {
                box.DisableTag(CONTENT_CALIBER_TAG);
            }
        }
    }
}

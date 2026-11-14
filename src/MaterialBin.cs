using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace GunsmithExpansion
{
    /// <summary>A bin for the printer's materials, built like the Ammo Case (AmmoCase.cs): a container taking scrap metal,
    /// filament, metal ingots and gun parts only, never locking, sold with its contents and typed MATERIAL while it holds
    /// one. 12 materials of 3x2 cells in 4x3 cells; no CONTAINER_TAG, like the Ammo Case and the beer case. No longer
    /// sold (the store has room enough and the Autoloader draws from all of it) but still registered so existing bins
    /// and their contents survive.</summary>
    internal static class MaterialBin
    {
        public const string ID = "gsx_material_bin";
        public const int COLS = 12, ROWS = 6;   // 4 x 3 materials of 3x2 cells
        public const long VALUE = 30;

        // Placeholder sprite: the game's old toolbox (4x3 cells), read at run time.
        private const string PLACEHOLDER_ATLAS = "Items/items_tool2", PLACEHOLDER_SPRITE = "toolbox_old";

        private const string MATERIAL = "MATERIAL";
        internal static readonly HashSet<string> MATERIALS = new HashSet<string> { "scrap_metal", "printer_plastic", "metal_ingot", "gun_part" };

        private static readonly ConditionalWeakTable<GameItem, GameInventory> contents = new ConditionalWeakTable<GameItem, GameInventory>();

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(ID, Create);
        }

        public static bool Is(GameItem item) => item != null && item.identifier == ID;

        private static GameItem Create()
        {
            (PixelWindow window, GameInventory inv) = DirectoryUtils.CreateInventoryWindow(COLS, ROWS);
            GameItem bin = ItemDirectory.CreateEmptyItem(ID).SetContentWindow(window).SetSpriteAndShape(PLACEHOLDER_ATLAS, PLACEHOLDER_SPRITE);
            bin.name = Gsx.L(ID + "_name");
            bin.shortDescription = Gsx.L(ID + "_desc");
            bin.flavorText = Gsx.L(ID + "_flavor");
            bin.EnableManufacturer("spacer");
            bin.unitValue = VALUE;
            inv.mayInventoryAddItemFunc = (GameItem item, GameInventory _) =>
                GeneralHelper.IsItemOwned(item) && !item.IsTag("CONTAINER_TAG") && !Is(item) && MATERIALS.Contains(item.identifier);
            inv.onSlotAddItemEndFunc += (_, parent, _) => Refresh(bin, parent);
            inv.onSlotRemoveItemEndFunc += (_, parent, _) => Refresh(bin, parent);
            contents.AddOrUpdate(bin, inv);
            return bin;
        }

        private static void Refresh(GameItem bin, GameInventory inv)
        {
            if (inv.childItems.Exists(i => i != null && !HopperHelper.IsHopper(i))) bin.SetGameItemType(MATERIAL);   // a hopper alone is no material
            else bin.RemoveGameItemType(MATERIAL);
        }
    }
}

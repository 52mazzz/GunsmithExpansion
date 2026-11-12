using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>The game restores each item's saved cells on load (SaveManager.DecodeNodesInternal: itemShape,
    /// itemModifiedShape), so an item whose sprite changed size keeps its old footprint in older saves. A prefix on the
    /// decoding gives the items listed in Resized the shape of a new item, keeping their saved place, flip and rotation.
    /// No ModHook runs on saved items before they are placed in their grids, hence the patch. Guns and frames only: an
    /// attachment's modified shape is its view on the gun, which this would overwrite. Listed: shapes that changed
    /// between published versions (16 px cells with any visible pixel, like GameItem.BuildShapeFromSprite): Longsight
    /// 30 -> 20 cells (frame 28 -> 20), Hornet 19 -> 17, Sentinel 10 12 -> 10 (frame 12 -> 10).</summary>
    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DecodeNodes), new[] { typeof(List<SaveItemNode>) })]
    internal static class SavedShapesPatch
    {
        private static readonly HashSet<string> Resized = new HashSet<string>
        {
            Guns.CARBINE, Guns.COMPACT_SMG, Guns.SERVICE_10,
            Printing.FrameId(Guns.CARBINE), Printing.FrameId(Guns.SERVICE_10),
        };

        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(SavedShapesPatch));

        private static void Prefix(List<SaveItemNode> savedItems)
        {
            if (savedItems == null) return;
            var made = new Dictionary<string, Fresh>();   // one fresh item per id, destroyed once read
            foreach (SaveItemNode node in savedItems)
            {
                if (node?.identifier == null || !node.identifier.StartsWith("gsx_", StringComparison.Ordinal)) continue;
                try
                {
                    if (!made.TryGetValue(node.identifier, out Fresh f))
                    {
                        GameItem item = DirectoryMaster.Item(node.identifier);   // a real item (GameObject, uniqueId)
                        f = item != null && item.identifier == node.identifier
                            ? new Fresh { shape = item.shape != null ? new GridShapeBuilder(item.shape) : null, fromMod = item.useSpriteFromMod,
                                atlas = item.spriteAtlasPath, path = item.spritePath }
                            : null;
                        GraphUtils.DestroyIfUnplaced(item);
                        made[node.identifier] = f;
                    }
                    if (f == null) continue;
                    FixSprite(node, f);
                    if (!Resized.Contains(node.identifier) || node.itemShape == null) continue;
                    GridShape shape = f.shape;
                    if (shape == null || Same(node.itemShape, shape)) continue;
                    GridShape transform = (GridShape)node.itemModifiedShape ?? node.itemShape;
                    node.itemShape = new GridShapeBuilder(shape);
                    node.itemModifiedShape = new GridShapeBuilder(shape).SetTransform(transform);
                    Gsx.Log?.Log("Saved shape of " + node.identifier + " updated to " + shape.width + "x" + shape.height);
                }
                catch (Exception e)
                {
                    Gsx.Log?.Error("Saved item shape: " + e);
                }
            }
        }

        private sealed class Fresh
        {
            public GridShape shape;
            public bool fromMod;
            public string atlas, path;
        }

        /// <summary>The save restores a sprite's atlas and name but not useSpriteFromMod, so an item whose sprite moved from a
        /// game atlas to the mod's showed "?" (GameItemElement.ResolveSpriteByName). Only a saved sprite that no longer
        /// resolves gets the fresh item's sprite; one set while playing (by us or another mod's skin) is kept.</summary>
        private static void FixSprite(SaveItemNode node, Fresh f)
        {
            if (string.IsNullOrEmpty(f.atlas) || string.IsNullOrEmpty(f.path)) return;
            if (node.spriteAtlasPath == f.atlas && node.spritePath == f.path) return;
            LoadedMod owner = node.spriteAtlasPath == null ? null
                : ModLoader.Mods.Find(m => m.Manifest != null && m.Manifest.ID == node.spriteAtlasPath);
            bool broken = f.fromMod
                ? owner?.Sprites == null || node.spritePath == null || !owner.Sprites.ContainsKey(node.spritePath)
                : owner != null || node.spritePath == null || RenderHandler.TryLoadFromAtlas(node.spriteAtlasPath, node.spritePath) == null;
            if (!broken) return;
            Gsx.Log?.Log("Saved sprite of " + node.identifier + ": " + node.spriteAtlasPath + "/" + node.spritePath + " -> " + f.atlas + "/" + f.path);
            node.spriteAtlasPath = f.atlas;
            node.spritePath = f.path;
        }

        private static bool Same(GridShape a, GridShape b)
        {
            if (a.width != b.width || a.height != b.height) return false;
            for (int y = 0; y < a.height; y++)
            {
                for (int x = 0; x < a.width; x++)
                {
                    if (a.GetLocal(x, y) != b.GetLocal(x, y)) return false;
                }
            }
            return true;
        }
    }
}

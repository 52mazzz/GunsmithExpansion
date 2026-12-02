using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>The game restores each item's saved cells on load (SaveManager.DecodeNodesInternal: itemShape,
    /// itemModifiedShape), so an item whose sprite changed size keeps its old footprint in older saves. A prefix on the
    /// decoding gives the items listed in Resized the shape of a new item, keeping their saved place, flip and rotation.
    /// No ModHook runs on saved items before they are placed in their grids, hence the patch (also the Longsight's parts, RailSlot). Guns and frames only: an
    /// attachment's modified shape is its view on the gun, which this would overwrite. Listed: shapes that changed
    /// between published versions (16 px cells with any visible pixel, like GameItem.BuildShapeFromSprite): Longsight
    /// 30 -> 20 -> 17 cells (frame 28 -> 20 -> 17, no built-in magazine), Hornet 19 -> 17, Sentinel 10 and Warden-10 12 -> 10 -> 9 (frame
    /// 12 -> 10 -> 9), Malorian 23 -> 11. A shape that grows could overlap its neighbours here; such items are fixed after load where cells are free (Production.RepairShapes).</summary>
    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DecodeNodes), new[] { typeof(List<SaveItemNode>) })]
    internal static class SavedShapesPatch
    {
        private static readonly HashSet<string> Resized = new HashSet<string>
        {
            Guns.CARBINE, Guns.COMPACT_SMG, Guns.SERVICE_10, Guns.LL_PISTOL, Guns.MALORIAN, Crucible.ID,
            Printing.FrameId(Guns.CARBINE), Printing.FrameId(Guns.SERVICE_10), VexPoster.ITEM_VEX, VexPoster.ITEM_GAME,
        };
        private static readonly string[] Posters = { VexPoster.ITEM_VEX, VexPoster.ITEM_GAME };   // folded: 9 -> 3 cells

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
                                atlas = item.spriteAtlasPath, path = item.spritePath,
                                railMap = node.identifier == Guns.CARBINE ? RailSlot.Map(item) : null }
                            : null;
                        GraphUtils.DestroyIfUnplaced(item);
                        made[node.identifier] = f;
                    }
                    if (f == null) continue;
                    FixSprite(node, f);
                    RailSlot.Migrate(node, f.railMap);
                    if (!Resized.Contains(node.identifier) || node.itemShape == null) continue;
                    GridShape shape = f.shape;
                    if (shape == null || Same(node.itemShape, shape) || !f.fromMod && Array.IndexOf(Posters, node.identifier) >= 0) continue;   // poster drawing not made yet: deed fallback
                    // Only shrink / keep within transformed global bounds before grid placement; growing or shifted
                    // orientations are repaired after load (RepairGrown) so a resized item never overlaps neighbours.
                    GridShape transform = (GridShape)node.itemModifiedShape ?? node.itemShape;
                    GridShapeBuilder nextModified = new GridShapeBuilder(shape).SetTransform(transform);
                    if (!FitsInsideGlobal(nextModified, transform)) continue;
                    node.itemShape = new GridShapeBuilder(shape);
                    node.itemModifiedShape = nextModified;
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
            public int[] railMap;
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

        private static bool FitsInsideGlobal(GridShape next, GridShape prev)
        {
            for (int y = 0; y < next.height; y++)
            {
                for (int x = 0; x < next.width; x++)
                {
                    if (next.GetLocal(x, y) == 0) continue;
                    (int gx, int gy) = next.ForwardTransform(x, y);
                    if (gx < prev.minX || gy < prev.minY || gx >= prev.minX + prev.globalWidth || gy >= prev.minY + prev.globalHeight) return false;
                    if (prev.Get(gx, gy) == 0) return false;
                }
            }
            return true;
        }

        public static void Register() => ModHook.OnGameLoadedLate += RepairGrown;
        public static void Unregister() => ModHook.OnGameLoadedLate -= RepairGrown;

        /// <summary>Updates saved guns whose shape grew (e.g. Malorian 5x3 -> 6x3) without ever overlapping neighbours.</summary>
        private static void RepairGrown()
        {
            try
            {
                EmporiumEntry store = EmporiumEntry.Instance;
                if (store == null) return;
                var targets = new Dictionary<string, GridShape>();
                var toFix = new List<(GameItem item, GridShape target)>();
                foreach (GameItem item in store.GetAllOwnedItems())
                {
                    if (item?.identifier == null || !Resized.Contains(item.identifier) || item.shape == null) continue;
                    if (!targets.TryGetValue(item.identifier, out GridShape freshShape))
                    {
                        GameItem fresh = DirectoryMaster.Item(item.identifier);
                        freshShape = fresh?.shape != null && (fresh.useSpriteFromMod || Array.IndexOf(Posters, item.identifier) < 0)
                            ? new GridShapeBuilder(fresh.shape) : null;   // poster drawing not made yet: keep its shape
                        GraphUtils.DestroyIfUnplaced(fresh);
                        targets[item.identifier] = freshShape;
                    }
                    if (freshShape != null && !Same(item.shape, freshShape)) toFix.Add((item, freshShape));
                }
                foreach (var (item, target) in toFix) RepairItemShape(item, target, store);
            }
            catch (Exception e)
            {
                Gsx.Log?.Error("Grown item shapes: " + e);
            }
        }

        private static void RepairItemShape(GameItem item, GridShape target, EmporiumEntry store)
        {
            GameInventory inv = item.parentInventory;
            GridShape oldShape = item.shape?.Clone(), oldModified = item.modifiedShape?.Clone();
            bool fits;
            item.shape = new GridShapeBuilder(target);
            try
            {
                fits = inv == null || item.CheckValidShapeState();
            }
            finally
            {
                item.shape = oldShape;
            }
            if (fits)
            {
                item.SetShape(new GridShapeBuilder(target));
                Gsx.Log?.Log("Saved shape of " + item.identifier + " updated to " + target.width + "x" + target.height + " in place.");
                return;
            }
            if (!(inv is GameGridInventory) || inv.overrideLockRemove || inv.overrideLockInsert)
            {
                Gsx.Log?.Log("Saved shape of " + item.identifier + " kept until next load: no free cells where it lies.");
                return;
            }
            if (!inv.Expel(item)) return;
            try
            {
                item.SetShape(new GridShapeBuilder(target));
                foreach (GraphNodeStorage to in new GraphNodeStorage[] { inv, store.backInvinvElement, store.invElement })
                {
                    if (GraphUtils.TryAcceptAll(to, item) == 0 && item.parentInventory != null)
                    {
                        Gsx.Log?.Log("Saved shape of " + item.identifier + " updated to " + target.width + "x" + target.height
                            + ", moved " + (to == inv ? "within its grid." : "to the store."));
                        return;
                    }
                }
                item.shape = oldShape;
                item.modifiedShape = oldModified;
                inv.UncheckedAccept(item);
                Gsx.Log?.Log("Saved shape of " + item.identifier + " kept until next load: no room for it.");
            }
            catch (Exception e)
            {
                if (item.parentInventory == null)
                {
                    item.shape = oldShape;
                    item.modifiedShape = oldModified;
                    inv.UncheckedAccept(item);
                }
                Gsx.Log?.Error("Grown item shape " + item.identifier + ": " + e);
            }
        }
    }
}

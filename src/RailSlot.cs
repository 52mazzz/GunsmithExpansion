using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>The Longsight had no rail slot before its redraw. A save keeps each fitted part with the number of the
    /// inventory node it sat in (SaveManager.EncodeNode: breadth-first order of the gun's non-item nodes), so the new rail
    /// panel shifts the numbers of the slots after it. Map(fresh) gives, for each old number, the node's number on a gun
    /// with the rail: the same walk with the rail panel's nodes left out, which is the old gun's walk.</summary>
    internal static class RailSlot
    {
        private const string RAIL_ROLE = "mech_gun_tag_rail";

        public static int[] Map(GameItem fresh)
        {
            var row = fresh?.contentWindow?.childElement as MachineryPanelRow;
            if (row == null) return null;
            var rail = new HashSet<GraphNodeStorage>();
            foreach (MachineryPanel panel in row.Panels)
            {
                if (panel.role != RAIL_ROLE) continue;
                var nodes = new List<GraphNodeStorage>();
                panel.CollectStorage(nodes);
                var stack = new Stack<GraphNodeStorage>(nodes);
                while (stack.Count > 0)
                {
                    GraphNodeStorage node = stack.Pop();
                    if (node == null || node is GameItem || !rail.Add(node)) continue;
                    foreach (GraphNodeStorage child in node.children) stack.Push(child);
                }
            }
            if (rail.Count == 0) return null;

            // Same walk as SaveManager.EncodeNode / DecodeNodesInternal.
            var map = new List<int>();
            var seen = new HashSet<GraphNodeStorage>();
            var queue = new Queue<GraphNodeStorage>(fresh.children);
            int index = 0;
            while (queue.Count > 0)
            {
                GraphNodeStorage node = queue.Dequeue();
                if (node is GameItem) continue;
                if (seen.Add(node))
                {
                    if (!rail.Contains(node)) map.Add(index);
                    index++;
                }
                foreach (GraphNodeStorage child in node.children) queue.Enqueue(child);
            }
            return map.ToArray();
        }

        /// <summary>Moves a saved Longsight's parts to the new numbers and marks it, once.</summary>
        public static void Migrate(SaveItemNode node, int[] map)
        {
            if (map == null || node.itemState == null || node.itemState.IsTag(Guns.RAIL_TAG)) return;
            List<int> slots = node.childItemInventoryNode;
            for (int i = 0; slots != null && i < slots.Count; i++)
            {
                int old = slots[i];
                if (old >= 0 && old < map.Length) slots[i] = map[old];
            }
            node.itemState.EnableTag(Guns.RAIL_TAG);
            Gsx.Log?.Log("Saved Longsight " + node.uuid + ": " + (slots?.Count ?? 0) + " part(s) moved for the rail slot");
        }
    }
}

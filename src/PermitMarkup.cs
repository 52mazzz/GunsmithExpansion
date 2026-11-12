namespace GunsmithExpansion
{
    /// <summary>Restricted (permit) markup for what a case holds. The game applies it only to the item put on the back
    /// counter (PermitHelper.ApplyRestrictedFeature), never to its children, unlike the contraband markup
    /// (ApplyContrabandFeatureToChildren). So a gun or round a permit covers has no markup inside the Ammo Case or Gun
    /// Locker. No game hook covers this: the case's own slot and inventory events do the job.</summary>
    internal static class PermitMarkup
    {
        public static void Watch(GameItem container, params GameInventory[] inventories)
        {
            // Case put on the counter (item events run before PlayerStore.AddedItemToWeightedArea).
            container.onSlotAddItemFunc += (_, _, _) => Apply(container);
            // Item put into a case already on the counter (the game's own handler ran just before).
            foreach (GameInventory inv in inventories)
            {
                inv.onSlotAddItemEndFunc += (added, _, _) => ApplyTo(added);
            }
        }

        private static void Apply(GameItem container)
        {
            foreach (GameItem child in container.FindAllChildItems())
            {
                Mark(child);
            }
        }

        private static void ApplyTo(GameItem added)
        {
            if (added == null) return;
            Mark(added);
            foreach (GameItem child in added.FindAllChildItems())
            {
                Mark(child);
            }
        }

        /// <summary>Only an owned item in a container on the back counter in front of a buying client (the game's contraband test).</summary>
        private static void Mark(GameItem item)
        {
            if (item.IsInsideContainerPlacedForSelling())
            {
                PermitHelper.ApplyRestrictedFeature(item);
            }
        }
    }
}

using System;
using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>Removes from a loaded save the items of the withdrawn Workshop-only 1.1.4 upload: 28 guns "nu_gsx_*", the
    /// Field Tripod and the Quay Ammo Carrier. Without their DLL the game loads each as an empty item
    /// (ItemDirectory.CreateEmptyItem) and drops what was mounted in it. Skipped while a mod still provides them (Neon
    /// Undertow ships the same items, DirectoryMaster.Has). Uses ModHook.OnGameLoadedLate and EmporiumEntry.GetAllItems.</summary>
    internal static class RemovedItems
    {
        public static void Register() => ModHook.OnGameLoadedLate += Apply;

        public static void Unregister() => ModHook.OnGameLoadedLate -= Apply;

        public static void Apply()
        {
            EmporiumEntry store = EmporiumEntry.Instance;
            if (store == null) return;
            // Neon Undertow ships the same ids: while it is installed, even disabled or not yet approved, its guns are kept
            // (empty items that come back when Neon is on again).
            if (ModLoader.Mods.Exists(m => m?.Manifest != null && m.Manifest.ID == NeonDevMenu.NEON_ID)) return;
            List<GameItem> all = store.GetAllItems();
            List<GameItem> gone = new List<GameItem>();
            for (int i = 0; i < all.Count; i++)
            {
                GameItem item = all[i];
                if (item == null) continue;
                string id = item.identifier;
                if (id == null) continue;
                if (!id.StartsWith("nu_gsx_", StringComparison.Ordinal) && id != "nu_mount_quay_carrier" && id != "nu_mount_field_tripod") continue;
                if (DirectoryMaster.Has<GameItem>(id)) continue;
                gone.Add(item);
            }
            for (int i = 0; i < gone.Count; i++) gone[i].Destroy();
            if (gone.Count > 0) UnityEngine.Debug.Log("[Gunsmith Expansion] Removed " + gone.Count + " item(s) of the withdrawn 1.1.4 from the save.");
        }
    }
}

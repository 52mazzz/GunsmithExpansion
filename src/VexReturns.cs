using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GunsmithExpansion
{
    internal static class VexReturns
    {
        private const string KEY = "vex_undelivered_items";

        [Serializable]
        private sealed class Parcel
        {
            public string tree;
            public string features;
        }

        [Serializable]
        private sealed class Ledger
        {
            public List<Parcel> parcels = new List<Parcel>();
        }

        private static Ledger Read()
        {
            string json = ModHelper.GetModData(Gsx.MOD_ID, KEY);
            return string.IsNullOrEmpty(json) ? new Ledger() : JsonUtility.FromJson<Ledger>(json);
        }

        private static void Write(Ledger ledger) =>
            ModHelper.SetModData(Gsx.MOD_ID, KEY, ledger.parcels.Count == 0 ? "" : JsonUtility.ToJson(ledger));

        // Only whole stacks move: a failed delivery leaves exactly what was recorded.
        /// <summary>After returning from an afterhour trip, rescues owned items the game left in a pocket/bag slot (not saved) because the shop was full.</summary>
        internal static void RescuePockets(string locationId)
        {
            EmporiumEntry store = EmporiumEntry.Instance;
            if (store == null) return;
            bool rescued = false;
            foreach (GameSlotInventory slot in new[] { store.afterhourPocketSlotInvBackpack, store.afterhourPocketSlotInvLeft, store.afterhourPocketSlotInvRight })
            {
                GameItem item = slot?.childItem;
                if (item == null || item.identifier == null || !GeneralHelper.IsItemOwned(item)) continue;
                // At Vex every item; elsewhere only ours, the rest stays as in the base game.
                if (locationId != NightShop.LOCATION_ID && !item.identifier.StartsWith("gsx_", StringComparison.Ordinal)) continue;
                Gsx.Log.Log("Afterhour pocket rescue (" + (locationId ?? "?") + "): " + item.identifier + ".");
                BringHome(item, store);
                rescued = true;
            }
            if (rescued && locationId != NightShop.LOCATION_ID) NotifyPending();
        }

        private static bool Place(GameItem item, EmporiumEntry store)
        {
            foreach (GameGridInventory grid in new[] { store.backInvinvElement, store.invElement, store.showcaseElement })
            {
                SlotMarker slot = grid?.TryFindOneValidInventorySlot(item);
                int count = item.unitCount;
                if (slot != null && slot.numTransfer >= count && slot.TryAcceptOnce(count) == count) return true;
            }
            return false;
        }

        public static void BringHome(GameItem item, EmporiumEntry store)
        {
            try { Keep(item, store); }
            catch (Exception e)
            {
                // the game's own route then, so the rest of the bag still comes home
                Gsx.Log.Warning("Vex return: " + e);
                if (item is GameItemElement element && !element.IsDestroyed()) GraphUtils.EmporiumTryAdd(store.backInvinvElement, item);
            }
        }

        private static void Keep(GameItem item, EmporiumEntry store)
        {
            if (item == null || Place(item, store)) return;
            PlayerStore player = PlayerStore.Instance;
            // EncodeItem writes features to the player's save scratch list, separately from the item tree.
            var previous = player.savedItemFeatureList;
            var features = new List<ItemFeature>();
            Parcel parcel;
            try
            {
                player.savedItemFeatureList = features;
                parcel = new Parcel {
                    tree = player.EncodeItem(item),
                    features = features.Count == 0 ? "" : Convert.ToBase64String(ES3.Serialize(features))
                };
            }
            finally { player.savedItemFeatureList = previous; }
            Ledger ledger = Read();
            ledger.parcels.Add(parcel);
            Write(ledger);
            try { item.CloseContentWindow(includeChildren: true); }
            finally { item.Destroy(); }   // recorded: never also sent home by BringHome
        }

        public static void NotifyPending()
        {
            if (!string.IsNullOrEmpty(ModHelper.GetModData(Gsx.MOD_ID, KEY)))
                StoreUIManager.Instance?.Notify(Gsx.L("shop_return_pending"));
        }

        public static void Deliver()
        {
            EmporiumEntry store = EmporiumEntry.Instance;
            if (store == null || MapUIManager.Instance?.IsOutside == true) return;
            Ledger ledger = Read();
            for (int i = ledger.parcels.Count - 1; i >= 0; i--)
            {
                GameItem item = null;
                try
                {
                    Parcel parcel = ledger.parcels[i];
                    var nodes = JsonUtility.FromJson<SaveState>(parcel.tree).saveItems;
                    if (nodes.Count == 0 || nodes.Any(n => n.itemType == typeof(GameCharacterItem).FullName
                        ? !DirectoryMaster.Has<GameCharacterItem>(n.identifier) : !DirectoryMaster.Has<GameItem>(n.identifier))) continue;
                    var features = string.IsNullOrEmpty(parcel.features) ? null :
                        ES3.Deserialize<List<ItemFeature>>(Convert.FromBase64String(parcel.features));
                    item = SaveManager.DecodeNodes(nodes);
                    if (item == null) continue;
                    var members = GraphUtils.FindAllChildrenType<GameItem>(item);
                    members.Add(item);
                    // Same as the game's loader: clear factory features, restore saved ones, skip those whose owner is unknown.
                    foreach (GameItem member in members) member.RemoveAllFeature();
                    if (features != null)
                        foreach (ItemFeature f in features)
                            members.FirstOrDefault(m => m.uniqueId == f.parentItemUniqueId)?.itemFeatures.Add(f);
                    if (!Place(item, store)) continue;
                    item = null;
                    ledger.parcels.RemoveAt(i);
                    Write(ledger);
                }
                catch (Exception e) { Gsx.Log.Warning("Vex delivery: " + e); }
                finally { Gsx.Discard(item); }
            }
        }
    }
}

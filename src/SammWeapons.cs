using System;
using HarmonyLib;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    internal static class SammWeapons
    {
        public const string PIPE = "gsx_pipe_gun";
        public const string EDGE = "gsx_liberation_edge";
        private const string REQUEST_DAY = "samm_edge_request_day";
        private const string REQUEST_ID = Gsx.MOD_ID + ".liberation_edge";
        public static bool Enabled { get; private set; }

        public static void Register()
        {
            Enabled = true;
            ModHook.OnGenerateCustomerVeryLate += StockSellers;
            ModHook.OnShutterOpenedEarly += PostRequest;
        }

        public static void Unregister()
        {
            Enabled = false;
            ModHook.OnGenerateCustomerVeryLate -= StockSellers;
            ModHook.OnShutterOpenedEarly -= PostRequest;
        }

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(PIPE, CreatePipe);
            dir.Add(EDGE, CreateEdge);
        }

        private static GameItem CreateWeapon(string id, int value, int contraband)
        {
            var item = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            item.name = Gsx.L(id + "_name");
            item.shortDescription = Gsx.L(id + "_desc");
            item.flavorText = Gsx.L(id + "_flavor");
            item.SetGameItemType("WEAPON");
            item.SetValue(value);
            ContrabandHelper.InitContrabandItem(item, contraband);
            return item;
        }

        private static GameItem CreatePipe()
        {
            GameItem item = CreateWeapon(PIPE, 65, 1);
            item.SetGameItemType("FIREARM");
            item.SetGameItemType("MAKESHIFT");
            AudioHelper.InitGun(item);
            GunHelper.InitGun(item, firepower: 19, style: 5, reliability: 22, recoil: 30,
                ergonomics: 35, accuracy: 16, caliber: 22, repairbility: 65, moddable: false);
            GunHelper.SetEquipmentCondition(item, Cond.Good);
            return item;
        }

        private static GameItem CreateEdge()
        {
            GameItem item = CreateWeapon(EDGE, 240, 3);
            item.SetGameItemType("MELEE_WEAPON");
            HusbandryHelper.InitBladeItem(item);
            return item;
        }

        private static void StockSellers(StoreClientManager manager)
        {
            if (manager?.clientStack == null) return;
            foreach (StoreClient client in manager.clientStack) StockSeller(client);
        }

        internal static StoreClient StockSeller(StoreClient client, bool guaranteed = false)
        {
            bool pipe = client?.identifier == "ll_gun_seller";
            if (!pipe && client?.identifier != "revRaider") return client;
            Dialogue stock = pipe ? client.mainDialogue : client.mainDialogue?.nextDialogue?.nextDialogue;
            if (stock == null) return client;
            Action always = pipe ? (Action)PlacePipe : PlaceEdge;
            Action roll = pipe ? (Action)OfferPipe : OfferEdge;
            // A queued F9 seller can also pass through customer generation.
            if (stock.endAction != null && Array.IndexOf(stock.endAction.GetInvocationList(), always) >= 0) return client;
            stock.endAction -= roll;
            stock.endAction += guaranteed ? always : roll;
            return client;
        }

        private static void OfferPipe() { if (Enabled && RNG.Roll(20)) PlacePipe(); }
        private static void OfferEdge() { if (Enabled && RNG.Roll(15)) PlaceEdge(); }

        private static void PlacePipe()
        {
            try
            {
                if (Enabled)
                    PlayerStore.Instance.AddDirectSellingItemToTable(Guns.Make(PIPE, RNG.Roll(50) ? Cond.Poor : Cond.Fair));
            }
            catch (Exception e) { Gsx.Log.Warning("Pipe gun stock: " + e); }
        }

        private static void PlaceEdge()
        {
            try
            {
                if (!Enabled || !PlayerStore.Instance.TryAddDirectSellingItemToTable(EDGE)) return;
                if (ModHelper.GetModDataInt(Gsx.MOD_ID, REQUEST_DAY, 0) == 0 &&
                    !PlayerStore.Instance.storeRequests.Exists(r => r?.id == REQUEST_ID))
                    ModHelper.SetModDataInt(Gsx.MOD_ID, REQUEST_DAY, StoreStation.GetDayCounter() + 2);
            }
            catch (Exception e) { Gsx.Log.Warning("Liberation Edge stock: " + e); }
        }

        private static void PostRequest()
        {
            int due = ModHelper.GetModDataInt(Gsx.MOD_ID, REQUEST_DAY, 0);
            if (due == 0 || StoreStation.GetDayCounter() < due || !NetworkUpgrade.IsMarketplaceRequestsUnlocked()
                || !StoreReputation.IsPerkUnlocked("REV_REQUEST")) return;
            ActivateRequest();
        }

        internal static bool ActivateRequest()
        {
            var request = new StoreRequest
            {
                id = REQUEST_ID, title = Gsx.L("samm_edge_request_title"),
                description = Gsx.L("samm_edge_request_desc"), factionId = "FACTION_REVOLUTION",
                requesterName = StoreRequestList.GetRandomCellName(), requiredItem = EDGE, requiredItemCount = 1,
                useCustomItemName = true, requestedItem = Gsx.L(EDGE + "_name"),
                duration = 7, creditReward = 500, reputationReward = 0
            };
            StoreRequest.ActivateRequest(request);
            if (!StoreRequest.IsRequestActive(request)) return false;
            ModHelper.SetModDataInt(Gsx.MOD_ID, REQUEST_DAY, 0);
            return true;
        }
    }

    // There is no per-search hook. The loot group is shared with debris and a scanner can roll it twice.
    [HarmonyPatch(typeof(ScavHelper), nameof(ScavHelper.ScavengeDumpingGrounds))]
    internal static class SammDumpSearchPatch
    {
        private static bool devSearch;

        internal static void DevSearch()
        {
            devSearch = true;
            try { ScavHelper.ScavengeDumpingGrounds(); }
            finally { devSearch = false; }
        }

        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(SammDumpSearchPatch));

        private static void Prefix(out int __state) =>
            __state = SammWeapons.Enabled ? PlayerStore.Instance.scavengingAttempts : -1;

        private static void Postfix(int __state)
        {
            try
            {
                if (__state < 0 || !SammWeapons.Enabled || PlayerStore.Instance.scavengingAttempts <= __state) return;
                var ground = EmporiumEntry.Instance?.afterhourInventory;
                if (ground == null || (!devSearch && !RNG.Roll(1))) return;
                GameItem pipe = Guns.Make(SammWeapons.PIPE, Cond.Poor);
                GeneralHelper.SetItemOwned(pipe);
                if (GraphUtils.TryAcceptAllOrDestroy(ground, pipe, "dumping ground full"))
                    StoreUIManager.Instance.Notify(Gsx.L("samm_pipe_found"));
                else if (devSearch)
                    StoreUIManager.Instance.Notify("No room on the ground for the Pipe Gun.");
            }
            catch (Exception e) { PatchGuard.Fail(nameof(SammDumpSearchPatch), e); }
        }
    }
}

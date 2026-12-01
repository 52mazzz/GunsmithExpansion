using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>
    /// Vex's lucky cats, the black market's gun permits (white I, black II, gold III), built like the game's permits
    /// (StoreShutterButton.HandlePermit):
    ///  - given on the back counter at the shutter's opening once contract N is signed and Black Market reputation
    ///    reaches 20 / 40 / 60;
    ///  - taken back by her courier when it falls under 0 / 20 / 40 (20 below the given threshold, like the permits);
    ///    until then it covers its tier (Progression.HasBlackMarketCover);
    ///  - in the display case it draws Vex's buyers of its tier like a permit (ShowcaseHelper.GetDisplayCasePrediction):
    ///    same chances, shown in the Clientele panel and rolled on normal customer slots, so each takes one's place.
    /// Given again if lost (sold, binned) while still held, except while the game's permit of its tier is held.
    /// </summary>
    internal static class VexCats
    {
        public static string CatId(int n) => "gsx_vex_cat_" + n;    // item id = sprite (Textures/Items), like gsx_vex_card
        private static string KeyHeld(int n) => "vex_cat_held_" + n;
        private static readonly int[] REVOKE_BELOW = { 0, 0, 20, 40 };
        private const string KEY_ROLL_DAY = "vex_cat_roll_day";       // last day the cats' buyers were counted
        private const string KEY_REVOKE_DAY = "vex_cat_revoke_day";   // last day the courier was sent
        public const string REVOKE_COURIER_ID = Gsx.MOD_ID + ".vex_cat_courier";

        public static bool Held(int n) => PlayerStore.Instance != null && ModHelper.GetModDataBool(Gsx.MOD_ID, KeyHeld(n), false);
        private static void SetHeld(int n, bool held) => ModHelper.SetModDataBool(Gsx.MOD_ID, KeyHeld(n), held);

        public static void Register()
        {
            ModHook.OnShutterOpenedLate += GiveCats;
            ModHook.OnGameLoadedLate += MigrateClandestineSave;
            ModHook.OnGameLoadedLate += RestoreDossierTag;
            ModHook.OnGenerateCustomerEarly += SendRevokeCourier;
            ModHook.OnGenerateCustomerLate += CountMissedDays;
            // The game creates display case visitors by id (StoreClientListDict.CreateStoreClient, a list meant to be filled).
            for (int n = 1; n <= 3; n++)
            {
                int tier = n;
                StoreClientListDict.storeClientDict[Progression.SHADY_BUYER_ID + tier] = () => Progression.CreateShadyBuyer(tier);
            }
        }

        public static void Unregister()
        {
            ModHook.OnShutterOpenedLate -= GiveCats;
            ModHook.OnGameLoadedLate -= MigrateClandestineSave;
            ModHook.OnGameLoadedLate -= RestoreDossierTag;
            ModHook.OnGenerateCustomerEarly -= SendRevokeCourier;
            ModHook.OnGenerateCustomerLate -= CountMissedDays;
            for (int n = 1; n <= 3; n++) StoreClientListDict.storeClientDict.Remove(Progression.SHADY_BUYER_ID + n);
        }

        public static void RegisterItems(ModItemDirectory dir)
        {
            for (int n = 1; n <= 3; n++)
            {
                int tier = n;
                dir.Add(CatId(tier), () => Item(tier));
            }
        }

        /// <summary>Like the game's permit items (MiscItemDirectory.GunPermit1): no value, important.</summary>
        private static GameItem Item(int n)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(CatId(n)).SetSpriteAndShapeFromMod(Gsx.MOD_ID, CatId(n));
            item.name = Gsx.L("vex_cat_" + n + "_name");
            item.shortDescription = Gsx.L("vex_cat_" + n + "_desc_papers", REVOKE_BELOW[n]);   // VexPapers: draws them with the permit too
            item.flavorText = Gsx.L("vex_cat_" + n + "_flavor");
            item.unitValue = 0L;
            item.EnableTag("IMPORTANT_TAG");
            item.EnableTag("DOCUMENT");   // MiscItemDirectory.Dossier takes DOCUMENT
            return item;
        }

        /// <summary>DecodeNodesInternal overwrites itemState with the save's, so pre-3.0.1 cats need DOCUMENT restored on load.</summary>
        private static void RestoreDossierTag()
        {
            try
            {
                if (EmporiumEntry.Instance == null) return;
                foreach (GameItem item in EmporiumEntry.Instance.GetAllOwnedItems())
                {
                    if (item == null || item.IsTag("DOCUMENT")) continue;
                    string id = item.identifier;
                    if (id == "gsx_vex_cat_1" || id == "gsx_vex_cat_2" || id == "gsx_vex_cat_3")
                        item.EnableTag("DOCUMENT", skipValidate: true);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex's lucky cats (dossier tag): " + e);
            }
        }

        private static bool Owned(int n)
        {
            if (EmporiumEntry.Instance == null) return false;
            string id = CatId(n);
            foreach (GameItem item in EmporiumEntry.Instance.GetAllOwnedItems())
                if (item != null && item.identifier == id) return true;
            return false;
        }

        private static void GiveCats()
        {
            try
            {
                if (PlayerStore.Instance == null) return;
                for (int n = 1; n <= 3; n++)
                {
                    bool earned = Progression.IsSigned(n) && Progression.BlackMarketRep >= Progression.BLACK_MARKET_REP[n];
                    if (Held(n) ? Owned(n) : !earned) continue;
                    GameItem cat = Gsx.Make(CatId(n));
                    if (cat == null) continue;
                    // Back counter (the front one is the customers' side), else wherever there is room. Not ModHelper.MoveItemToBackCounter
                    // alone: a full counter loses the item silently.
                    GeneralHelper.SetItemOwned(cat, true);
                    if (EmporiumEntry.Instance != null) GraphUtils.TryAcceptAll(EmporiumEntry.Instance.backInvinvElement, cat);
                    if (cat.parentInventory == null) Gsx.Give(cat);
                    Gsx.Log.Log((Held(n) ? "Vex's lucky cat " + n + " was lost: given again." : "Vex's lucky cat " + n + " given."));
                    SetHeld(n, true);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex's lucky cats: " + e);
            }
        }

        /// <summary>Clandestine Gunsmith start: cat I already in the display case, like the vanilla Gunsmith start's permit.</summary>
        public static void GiveStartingCat()
        {
            GameItem cat = Gsx.Make(CatId(1));
            if (cat == null) return;
            ModHelper.MoveItemToDisplayCase(cat);
            if (cat.parentInventory == null) Gsx.Give(cat);
            SetHeld(1, true);
        }

        /// <summary>
        /// Clandestine Gunsmith saves made before the cats: a new game holds cat I from day 1 (GiveStartingCat) down to 0
        /// reputation, an old save only from 20 (GiveCats). Such a save has no "vex_cat_held_1" (new saves write it), so
        /// cat I is marked held and GiveCats puts it on the back counter at the next shutter opening.
        /// </summary>
        private static void MigrateClandestineSave()
        {
            try
            {
                if (PlayerStore.Instance == null || !ModHelper.IsStartingScenario(Perks.SCENARIO)) return;
                bool unset = ModHelper.GetModData(Gsx.MOD_ID, KeyHeld(1)) == null;
                if (!unset || !Progression.IsSigned(1) || Progression.BlackMarketRep < REVOKE_BELOW[1]) return;
                SetHeld(1, true);
                Gsx.Log.Log("Clandestine Gunsmith save from before Vex's lucky cats: cat I held, given at the next shutter opening.");
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex's lucky cats (old save): " + e);
            }
        }

        /// <summary>F9 (DevMenu, black market route): every cat held; a missing one goes to the display case or any free room.</summary>
        internal static void DevHoldAll()
        {
            for (int n = 1; n <= 3; n++)
            {
                SetHeld(n, true);
                if (Owned(n)) continue;
                GameItem cat = Gsx.Make(CatId(n));
                if (cat == null) continue;
                GeneralHelper.SetItemOwned(cat, true);
                ModHelper.MoveItemToDisplayCase(cat);
                if (cat.parentInventory == null) Gsx.Give(cat);
            }
        }

        private static bool Revocable(int n) => Held(n) && Progression.BlackMarketRep < REVOKE_BELOW[n];

        private static void SendRevokeCourier(StoreClientManager manager)
        {
            try
            {
                if (PlayerStore.Instance == null) return;
                int day = StoreStation.GetDayCounter();
                if (ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_REVOKE_DAY, -1) == day) return;
                // No cat in the shop (permit held, or binned): nothing for the courier to take, the status just ends.
                for (int n = 1; n <= 3; n++)
                {
                    if (!Revocable(n) || Owned(n)) continue;
                    SetHeld(n, false);
                    Gsx.Log.Log("Vex's lucky cat " + n + " no longer held (none in the shop to take back).");
                }
                if (!Revocable(1) && !Revocable(2) && !Revocable(3)) return;
                ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_REVOKE_DAY, day);
                manager.AddClient(CreateRevokeCourier());
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex's lucky cats (courier): " + e);
            }
        }

        private static StoreClient CreateRevokeCourier()
        {
            StoreClient s = new StoreClient();
            s.identifier = REVOKE_COURIER_ID;
            s.displayName = Gsx.L("vex_courier_name");
            s.spriteName = SpriteDict.GetRandomShadySpriteName();
            s.clientFaction = "FACTION_BLACK_MARKET";
            s.dismissable = false;
            s.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            s.mainDialogue.SetText(s.displayName, Gsx.L("vex_cat_revoke_1"))
                .NextDialogue().SetText(s.displayName, Gsx.L("vex_cat_revoke_2"))
                .NextDialogue().SetText(s.displayName, Gsx.L("vex_cat_revoke_3")).SetEndAction(delegate
                {
                    for (int n = 1; n <= 3; n++)
                    {
                        if (!Revocable(n)) continue;
                        SetHeld(n, false);
                        foreach (GameItem item in EmporiumEntry.Instance.GetAllOwnedItems())
                            if (item != null && item.identifier == CatId(n)) item.Destroy();
                        Gsx.Log.Log("Vex's lucky cat " + n + " taken back.");
                    }
                    DialogUIManager.Instance.CurrentClientLeave();
                });
            // Sent in the morning; a sale may have brought the reputation back before he walks in.
            s.OnArrival = delegate
            {
                bool any = false;
                for (int n = 1; n <= 3; n++) any |= Revocable(n);
                if (any) return;
                s.mainDialogue = new Dialogue().SetText(s.displayName, Gsx.L("vex_cat_revoke_none")).SetEndAction(delegate
                {
                    DialogUIManager.Instance.CurrentClientLeave();
                });
                Gsx.Log.Log("Vex's courier walks in: nothing to take back any more.");
            };
            s.CompleteClientCreation();
            return s;
        }

        /// <summary>Tiers whose cat draws Vex's buyers today: in the display case, tier open without its permit.</summary>
        internal static List<int> DrawingTiers()
        {
            var tiers = new List<int>();
            if (PlayerStore.Instance == null || StoreStation.Instance == null || EmporiumEntry.Instance == null) return tiers;
            if (!Progression.ShadyDayAllowed(StoreStation.GetDayCounter())) return tiers;
            for (int n = 1; n <= 3; n++)
                if ((Progression.IsShadyStream(n) || VexPapers.BothStreams(n)) && ShowcaseHelper.IsShowcaseContainItemById(CatId(n))) tiers.Add(n);
            return tiers;
        }

        /// <summary>Right after the game's normal customers: each unmet cat buyer raises its tier's chance (OnGunBuyersRolled).</summary>
        private static void CountMissedDays(StoreClientManager manager)
        {
            try
            {
                int day = StoreStation.GetDayCounter();
                if (ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_ROLL_DAY, -1) == day) return;
                ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_ROLL_DAY, day);
                foreach (int n in DrawingTiers())
                {
                    string id = Progression.SHADY_BUYER_ID + n, cat = CatId(n);
                    bool came = manager.clientStack.Exists(c => c != null && c.identifier == id && c.attractedItemId == cat);
                    Progression.SetShadyMissed(n, came ? 0 : Progression.ShadyMissed(n) + 1);
                    if (came) Gsx.Log.Log("Vex's buyer of tier " + n + " drawn by her lucky cat.");
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex's lucky cats (count): " + e);
            }
        }
    }

    /// <summary>
    /// Adds the cats to the game's display case prediction right after its own gun buyers, so the Clientele panel shows
    /// them and normal customer slots roll them. No ModHook adds a display case visitor, so this is patched.
    /// </summary>
    [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.GetDisplayCasePrediction), new System.Type[0])]
    internal static class VexCatShowcasePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(VexCatShowcasePatch));

        private static void Postfix(List<(string, int, string)> __result)
        {
            try
            {
                if (__result == null) return;
                List<int> tiers = VexCats.DrawingTiers();
                if (tiers.Count == 0) return;
                int at = 0;
                for (int i = 0; i < __result.Count; i++)
                    if (Array.IndexOf(GameGunBuyers, __result[i].Item1) >= 0) at = i + 1;
                foreach (int n in tiers)
                {
                    string id = Progression.SHADY_BUYER_ID + n;
                    if (__result.Exists(e => e.Item1 == id)) continue;
                    __result.Insert(at++, (id, Progression.ShadyBuyerChance(n), VexCats.CatId(n)));
                }
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(VexCatShowcasePatch), e);
            }
        }

        private static readonly string[] GameGunBuyers = { "ll_gun_buyer", "merc_gun_buyer", "ul_gun_buyer" };
    }
}

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace GunsmithExpansion
{
    /// <summary>
    /// Vex's phone line, built like the game's phone contacts (PhoneClientList, StorePhoneClient): a business card
    /// with her number (8390, V-E-X on a keypad), then two calls. "Send me a buyer": a buyer of the highest tier she
    /// covers comes tomorrow, commission paid on the phone. "Deliver materials": her courier comes tomorrow at her
    /// prices +20%, saving the night trip. After a service the line is busy for 4 days. The contact is saved with
    /// the game; the mod adds it to new games and to saves without it.
    /// </summary>
    internal static class VexPhone
    {
        public const long NUMBER = 8390;
        public const string CARD_ID = "gsx_vex_card";
        public const string CARD_VIEW = "gsx_vex_card_view";   // the card seen up close (137x85, like card_wild)
        public const string LOC_ID = Gsx.MOD_ID + ".vex";      // contact name key (ClientNamePatch)
        public const string DIALOG_ID = "GsxVex";
        public const int COOLDOWN_DAYS = 4;                     // the game's suppliers: 4 to 7
        /// <summary>Commission for a buyer, by tier: about a quarter of the order's base pay.</summary>
        public static readonly int[] BUYER_FEE = { 0, 25, 50, 90 };
        public const float DELIVERY_MULT = 1.2f;
        /// <summary>Whole-lot discount, like the game's sellers. The full delivery costs about Vex's own prices (1.2 x 0.85): it saves the trip, not credits.</summary>
        public const int WHOLESALE_DISCOUNT = -15;
        public const string COURIER_ID = Gsx.MOD_ID + ".vex_courier";

        private const string KEY_CARD_GIVEN = "vex_card_given";
        private const string KEY_BUYER_DAY = "phone_buyer_day";
        private const string KEY_BUYER_TIER = "phone_buyer_tier";
        private const string KEY_COURIER_DAY = "phone_courier_day";
        // Each service has its own wait, so the courier no longer blocks a buyer (and the reverse). Saved as the first free day.
        public const int COURIER_COOLDOWN_DAYS = 2;
        private const string KEY_BUYER_READY = "phone_buyer_ready";
        private const string KEY_COURIER_READY = "phone_courier_ready";
        private const string KEY_COURIER_LEFT = "phone_courier_left";   // lots still to come after the next visit (big order)

        private static int Wait(string key) => Math.Max(0, ModHelper.GetModDataInt(Gsx.MOD_ID, key, -1) - StoreStation.GetDayCounter());

        private static void Busy(string key, int days) => ModHelper.SetModDataInt(Gsx.MOD_ID, key, StoreStation.GetDayCounter() + days);

        internal static void DevClearWaits()
        {
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_BUYER_READY, -1);
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_COURIER_READY, -1);
        }

        public static void Register()
        {
            PhoneClientList.DialogFuncs[DIALOG_ID] = Call;
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnGameLoadedLate += OnGameLoaded;
            ModHook.OnGenerateCustomerNormal += AddVisitors;
        }

        public static void Unregister()
        {
            PhoneClientList.DialogFuncs.Remove(DIALOG_ID);
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnGameLoadedLate -= OnGameLoaded;
            ModHook.OnGenerateCustomerNormal -= AddVisitors;
        }

        // ---- the contact ------------------------------------------------------------------

        public static bool CardGiven => ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_CARD_GIVEN, false);

        private static void OnNewGame(string scenarioId) => EnsureContact();

        private static void OnGameLoaded() => EnsureContact();

        /// <summary>Adds Vex to the phone if the game lacks her (new game, old save); she answers once her card is handed over.</summary>
        public static StorePhoneClient EnsureContact()
        {
            Dictionary<long, StorePhoneClient> dict = PlayerStore.HasInstance ? PlayerStore.Instance.PhoneClientDict : null;
            if (dict == null) return null;
            if (!dict.TryGetValue(NUMBER, out StorePhoneClient vex) || vex == null)
            {
                vex = new StorePhoneClient
                {
                    displayName = "Vex",
                    locID = LOC_ID,
                    dialogFuncId = DIALOG_ID,
                    phoneClientType = StorePhoneClient.PhoneClientType.None,
                };
                dict[NUMBER] = vex;
            }
            else if (vex.dialogFuncId != DIALOG_ID)
            {
                Gsx.Log.Warning("Phone number " + NUMBER + " belongs to another contact (" + vex.dialogFuncId + "): Vex has no phone line.");
                return null;
            }
            vex.cooldownDuration = COOLDOWN_DAYS;
            if (CardGiven && vex.phoneState == StorePhoneClient.PhoneState.NotResponding)
                vex.phoneState = StorePhoneClient.PhoneState.Regular;
            return vex;
        }

        /// <summary>
        /// Vex hands over her card once, like the game's contacts do (Joe Wild, Odin). At the store it lands in the middle of the front counter,
        /// owned (PlayerStore.AddDirectSellingItemToTableMiddle). At the armory the front counter is her wall board, so it goes on the back
        /// counter, which comes home with the player (NightShop.Leave). With no room it goes wherever the store has some.
        /// </summary>
        public static void GiveCard(bool atStore)
        {
            if (CardGiven) return;
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_CARD_GIVEN, true);
            GameItem card = Gsx.Make(CARD_ID);
            EmporiumEntry shop = EmporiumEntry.Instance;
            if (card != null && shop != null)
            {
                GeneralHelper.SetItemOwned(card, true);
                if (atStore) GraphUtils.TryAcceptAllMid(shop.frontInvinvElement, card);
                else GraphUtils.TryAcceptAll(shop.backInvinvElement, card);
            }
            if (card != null && card.parentInventory == null) Gsx.Give(card);
            EnsureContact();
            Gsx.Log.Log("Vex's card given (" + NUMBER + ").");
        }

        // ---- the call --------------------------------------------------------------------------

        private static string Name => Gsx.L("shop_vex_name");
        private const string PLAYER = "PLAYER";   // the game's title for the player's lines

        public static int Fee(int tier) => BUYER_FEE[Math.Max(0, Math.Min(3, tier))];

        private static void EndCall() => PhoneUIManager.Instance?.OnPhoneDialogEnd();

        private static Dialogue Call(StorePhoneClient vex)
        {
            if (vex.phoneState == StorePhoneClient.PhoneState.Cooldown) return PhoneDialogList.GenericCooldown(Name);

            Dialogue d = new Dialogue();
            if (VexEvents.IsActive(VexEvents.RAID))
            {
                d.SetText(Name, Gsx.L("vex_phone_raid")).SetEndAction(EndCall);
                return d;
            }

            int tier = Progression.Tier;
            Dialogue menu = new Dialogue();
            menu.SetText(Name, Gsx.L("vex_phone_what"));

            Dialogue buyer = new Dialogue();
            int buyerWait = Wait(KEY_BUYER_READY);
            if (buyerWait > 0)
            {
                buyer.SetText(PLAYER, Gsx.L("vex_phone_choice_buyer_busy", buyerWait));
                menu.AddChoice(DirectoryMaster.Item("$"), "", "", buyer, null, () => false);
            }
            else
            // From tier 2 the player picks the tier (a permit-covered buyer leaves no evidence, one of Vex's does).
            if (tier >= 2)
            {
                buyer.SetText(PLAYER, Gsx.L("vex_phone_choice_buyer_any"));
                Dialogue which = buyer.NextDialogue();
                which.SetText(Name, Gsx.L("vex_phone_which_tier"));
                for (int n = 1; n <= tier; n++)
                {
                    int t = n;
                    Dialogue pick = new Dialogue();
                    pick.SetText(PLAYER, Gsx.L(Progression.HasPermit(t) ? "vex_phone_choice_tier_permit" : "vex_phone_choice_tier_shady", Gsx.Roman(t), Fee(t)));
                    which.AddChoice(DirectoryMaster.Item("$"), "", "", pick, delegate
                    {
                        OrderBuyer(vex, t);
                        pick.NextDialogue().SetText(Name, Gsx.L("vex_phone_buyer_ok")).SetEndAction(EndCall);
                    }, () => Gsx.Cash >= Fee(t));
                }
                menu.AddChoice(DirectoryMaster.Item("$"), "", "", buyer, null, () => Gsx.Cash >= Fee(1));
            }
            else
            {
                buyer.SetText(PLAYER, Gsx.L(tier >= 1 ? "vex_phone_choice_buyer" : "vex_phone_choice_buyer_locked", Fee(tier)));
                menu.AddChoice(DirectoryMaster.Item("$"), "", "", buyer, delegate
                {
                    OrderBuyer(vex, Progression.Tier);
                    buyer.NextDialogue().SetText(Name, Gsx.L("vex_phone_buyer_ok")).SetEndAction(EndCall);
                }, () => Progression.Tier >= 1 && Gsx.Cash >= Fee(Progression.Tier));
            }

            Dialogue courier = new Dialogue();
            // A visit still to come counts as busy: a new order would overwrite the second lot of a big one.
            int courierWait = Math.Max(Wait(KEY_COURIER_READY), ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_COURIER_DAY, -1) >= 0 ? 1 : 0);
            courier.SetText(PLAYER, courierWait > 0 ? Gsx.L("vex_phone_choice_courier_busy", courierWait) : Gsx.L("vex_phone_choice_courier"));
            // One lot, or two on two days: twice the lot at once would not fit on the front counter (what does not fit is destroyed).
            Dialogue size = courier.NextDialogue();
            size.SetText(Name, Gsx.L("vex_phone_courier_size"));
            for (int n = 1; n <= 2; n++)
            {
                int lots = n;
                Dialogue pick = new Dialogue();
                pick.SetText(PLAYER, Gsx.L("vex_phone_choice_lots_" + lots));
                size.AddChoice(DirectoryMaster.Item("$"), "", "", pick, delegate
                {
                    Plan(KEY_COURIER_DAY, null, 0);
                    ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_COURIER_LEFT, lots - 1);
                    Busy(KEY_COURIER_READY, lots + COURIER_COOLDOWN_DAYS - 1);
                    pick.NextDialogue().SetText(Name, Gsx.L(lots > 1 ? "vex_phone_courier_ok_2" : "vex_phone_courier_ok")).SetEndAction(EndCall);
                });
            }
            menu.AddChoice(DirectoryMaster.Item("$"), "", "", courier, null, () => courierWait == 0);

            Dialogue bye = new Dialogue();
            bye.SetText(PLAYER, LocHelper.GetLocalizedDialoguePhone("end_call"));
            menu.AddChoice(DirectoryMaster.Item("$"), "", "", bye, delegate
            {
                bye.NextDialogue().SetText(Name, Gsx.L("vex_phone_bye")).SetEndAction(EndCall);
            });

            if (PhoneUIManager.Instance != null && PhoneUIManager.Instance.isQuickDialCall) return menu;   // like the game's contacts
            d.SetText(Name, Gsx.L("vex_phone_hello")).SetNextDialogue(menu);
            return d;
        }

        private static void OrderBuyer(StorePhoneClient vex, int tier)
        {
            PlayerStore.Instance.ModCash(-Fee(tier));
            Plan(KEY_BUYER_DAY, KEY_BUYER_TIER, tier);
            Busy(KEY_BUYER_READY, COOLDOWN_DAYS);
        }

        private static void Plan(string dayKey, string tierKey, int tier)
        {
            ModHelper.SetModDataInt(Gsx.MOD_ID, dayKey, StoreStation.GetDayCounter() + 1);
            if (tierKey != null) ModHelper.SetModDataInt(Gsx.MOD_ID, tierKey, tier);
        }

        private static bool Due(string dayKey)
        {
            int day = ModHelper.GetModDataInt(Gsx.MOD_ID, dayKey, -1);
            if (day < 0 || day > StoreStation.GetDayCounter()) return false;
            ModHelper.SetModDataInt(Gsx.MOD_ID, dayKey, -1);
            return true;
        }

        // ---- tomorrow's visitors ---------------------------------------------------------------

        private static void AddVisitors(StoreClientManager manager)
        {
            if (Due(KEY_BUYER_DAY))
            {
                int tier = Progression.ClampTier(ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_BUYER_TIER, 1));
                // no permit: one of hers (+25%, the risk), with its own id or the game drops it next to a display case buyer
                manager.AddClient(Progression.ExtraBuyer(tier, shady: !Progression.HasPermit(tier)));
                Gsx.Log.Log("Phone order: a tier " + tier + " buyer arrives today.");
            }
            if (Due(KEY_COURIER_DAY))
            {
                int left = ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_COURIER_LEFT, 0);
                if (left > 0)
                {
                    ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_COURIER_LEFT, left - 1);
                    Plan(KEY_COURIER_DAY, null, 0);
                }
                manager.AddClient(CreateCourier());
                Gsx.Log.Log("Phone order: Vex's courier arrives today.");
            }
        }

        private static List<(string id, int price)> Delivery()
        {
            var pack = new List<(string, int)>();
            int tier = Progression.Tier;
            // Ingots first: the lot fills the 18x4 front counter, and an item left there makes the last ones not fit (destroyed).
            if (tier >= 1) { pack.Add(("metal_ingot", 65)); pack.Add(("metal_ingot", 65)); }
            if (tier >= 2) pack.Add(("metal_ingot", 65));
            for (int i = 0; i < 4; i++) pack.Add(("printer_plastic", 16));
            for (int i = 0; i < 4; i++) pack.Add(("scrap_metal", 13));
            // Not more than 6 scrap: from contract II the lot fills the whole empty counter, and what does not fit is destroyed.
            if (tier >= 1) for (int i = 0; i < 2; i++) pack.Add(("scrap_metal", 13));
            pack.Add((Ammo.AMMO_22_RELOAD, 16));
            pack.Add((Ammo.AMMO_10_RELOAD, 26));
            return pack;
        }

        private static StoreClient CreateCourier()
        {
            StoreClient s = new StoreClient();
            s.identifier = COURIER_ID;
            s.displayName = Gsx.L("vex_courier_name");
            s.spriteName = SpriteDict.GetRandomShadySpriteName();
            s.clientFaction = "FACTION_BLACK_MARKET";
            s.isBargainAvailable = false;
            s.clientIntent = StoreClient.ClientIntent.SELL;
            // Item by item, or the whole lot at -15%; the suppliers' isRegularSellDisable would gray the buy button.
            s.isOfferWholesale = true;
            s.wholesaleDiscount = WHOLESALE_DISCOUNT;
            s.SetBudget(0);
            NightShop.KeepPrices(s);   // her prices stay on an item moved off the counter and back
            s.mainDialogue.SetText(s.displayName, Gsx.L("vex_courier_hello")).SetEndAction(delegate
            {
                foreach ((string id, int price) in Delivery())
                {
                    GameItem item = Gsx.Make(id);
                    if (item == null) continue;
                    if (!PlayerStore.Instance.TryAddDirectSellingItemToTable(item, isOwend: false, isStolen: false, ignorePerk: true)) continue;
                    NightShop.ApplyPrice(item, price, DELIVERY_MULT);
                }
            });
            s.allDoneDialogue = new Dialogue().SetText(s.displayName, Gsx.L("vex_courier_done")).SetEndAction(delegate
            {
                DialogUIManager.Instance.CurrentClientLeave();
            });
            s.CompleteClientCreation();
            return s;
        }

        // ---- the card item ---------------------------------------------------------------------

        public static void RegisterItems(ModItemDirectory dir) => dir.Add(CARD_ID, Card);

        private static GameItem Card()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(CARD_ID).SetSpriteAndShapeFromMod(Gsx.MOD_ID, CARD_ID);
            item.name = Gsx.L("gsx_vex_card_name");
            item.flavorText = Gsx.L("gsx_vex_card_flavor");
            item.unitValue = 0L;
            item.SetGameItemType("DOCUMENT");
            item.EnableTag("IMPORTANT_TAG");
            AudioHelper.InitCartonCard(item);
            item.canActivateSlotItemFunc = (_, _, _) => true;
            item.mayActivateSlotItemFunc = (_, _, _) => true;
            item.onActivateSlotItemFunc = delegate { VexCardView.Open(); };
            return item;
        }
    }

    /// <summary>
    /// The card seen up close: a copy of the game's green card panel (PaperUIManager.cardRev) with Vex's image.
    /// </summary>
    internal static class VexCardView
    {
        private static GameObject view;

        public static void Open()
        {
            PaperUIManager paper = PaperUIManager.Instance;
            if (paper == null) return;
            try
            {
                if (view == null) Build(paper);
                if (view == null) return;
                view.SetActive(true);
                view.transform.SetAsLastSibling();
                paper.audioSourcePickup?.Play();
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Could not open Vex's card: " + e);
            }
        }

        private static void Close()
        {
            if (view == null) return;
            view.SetActive(false);
            PaperUIManager.Instance?.audioSourceDrop?.Play();
        }

        private static void Build(PaperUIManager paper)
        {
            GameObject template = paper.cardRev;
            Sprite card = CustomUIManager.Instance?.GetModSprite(Gsx.MOD_ID, VexPhone.CARD_VIEW, quiet: true);
            if (template == null || card == null)
            {
                Gsx.Log.Warning("Vex's card view is unavailable: the cardRev panel or the " + VexPhone.CARD_VIEW + " sprite is missing.");
                return;
            }
            view = UnityEngine.Object.Instantiate(template, template.transform.parent, false);
            view.name = "GsxVexCard";
            view.SetActive(false);

            foreach (Image img in view.GetComponentsInChildren<Image>(true))
            {
                if (img.sprite == null || img.sprite.name.IndexOf("card", StringComparison.OrdinalIgnoreCase) < 0) continue;
                Rect old = img.sprite.rect;
                RectTransform rt = img.rectTransform;
                rt.sizeDelta = new Vector2(rt.sizeDelta.x * card.rect.width / old.width, rt.sizeDelta.y * card.rect.height / old.height);
                img.sprite = card;
            }
            // The green card prints Odin's motto over the image: no text on Vex's, and no localizer left to put it back.
            Gsx.DisableLocalizers(view);
            foreach (TMPro.TMP_Text t in view.GetComponentsInChildren<TMPro.TMP_Text>(true))
            {
                t.text = "";
                t.gameObject.SetActive(false);
            }
            int buttons = 0;
            foreach (Button b in view.GetComponentsInChildren<Button>(true))
            {
                b.onClick = new Button.ButtonClickedEvent();   // also drops the copied calls to CloseCard("card_rev")
                b.onClick.AddListener(Close);
                buttons++;
            }
            if (buttons == 0)
            {
                Image hit = view.GetComponent<Image>() ?? view.AddComponent<Image>();
                if (hit.sprite == null) hit.color = new Color(0f, 0f, 0f, 0f);
                hit.raycastTarget = true;
                view.AddComponent<Button>().onClick.AddListener(Close);
            }
        }
    }

    /// <summary>Phone contacts are named from the game's ClientName table (StorePhoneClient.locID); this answers Vex's key.</summary>
    [HarmonyPatch(typeof(LocHelper), nameof(LocHelper.GetLocalizedClientName), new[] { typeof(string) })]
    internal static class VexContactNamePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(VexContactNamePatch));

        private static bool Prefix(string key, ref string __result)
        {
            if (key != VexPhone.LOC_ID) return true;
            __result = Gsx.L("shop_vex_name");
            return false;
        }
    }
}

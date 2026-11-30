using System;
using System.Collections.Generic;
using System.Text;

namespace GunsmithExpansion
{
    /// <summary>
    /// Made-to-order guns. Vanilla buyers need the gun already on the shelf, so now and then a buyer of an open tier
    /// (gun permit or Vex's cover) orders one instead: a normal order of that tier (no service or "best of its kind" ones),
    /// a deposit and a slip now, and the same order DAYS days later. The order keeps its full base price, so market
    /// modifiers apply as usual; the deposit comes off the pay at delivery and is refunded if the buyer leaves empty-handed.
    /// Built on ModHook.OnGenerateCustomerNormal, OnHandlingNightlyServicesLate, mod data and the game's slip item.
    /// </summary>
    internal static class Commission
    {
        public const string OFFER_ID = Gsx.MOD_ID + ".commission";
        public const string SLIP_ID = "gsx_commission_slip";
        public const int CHANCE = 15;            // % a day, while no commission is open
        public const int FIRST_DAY = 4;
        public const int DAYS = 3;               // back three days later
        public const int DEPOSIT_PERCENT = 25;   // of the base price, paid now, taken off at delivery

        private const string KEY_ROLL_DAY = "commission_roll_day";
        private const string KEY_RETURN_DAY = "commission_return_day";   // -1: none open
        private const string KEY_TIER = "commission_tier";
        private const string KEY_BASE = "commission_base";
        private const string KEY_DEPOSIT = "commission_deposit";
        private const string KEY_SPRITE = "commission_sprite";
        private const string KEY_TEXT = "commission_text";
        private const string KEY_MANDATORY = "commission_mandatory";
        private const string KEY_BONUS = "commission_bonus";

        /// <summary>Order of the buyer who came back today (memory only; a load rebuilds the day's clients).</summary>
        private static GunOrderData active;
        private static int activeDay = -1;
        private static bool delivered;

        public static void Register()
        {
            ModHook.OnGenerateCustomerNormal += AddVisitors;
            ModHook.OnHandlingNightlyServicesLate += AnnounceReturn;
            ModHook.OnGameLoadedInit += Forget;
            ModHook.OnNewGameStarted += OnNewGame;
        }

        public static void Unregister()
        {
            ModHook.OnGenerateCustomerNormal -= AddVisitors;
            ModHook.OnHandlingNightlyServicesLate -= AnnounceReturn;
            ModHook.OnGameLoadedInit -= Forget;
            ModHook.OnNewGameStarted -= OnNewGame;
        }

        private static void Forget()
        {
            active = null;
            activeDay = -1;
            delivered = false;
        }

        private static void OnNewGame(string _) => Forget();

        public static void RegisterItems(ModItemDirectory dir) => dir.Add(SLIP_ID, CreateSlip);

        private static int ReturnDay => ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_RETURN_DAY, -1);
        public static bool IsOpen => ReturnDay >= 0;
        // The accepted tier stays in the order book after the buyer returns.
        public static bool HasAcceptedOrder => ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_TIER, 0) > 0;
        public static int Deposit => ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_DEPOSIT, 0);

        public static bool IsActive(GunOrderData order) => order != null && order == active;

        // ---- the day's clients ------------------------------------------------------------------

        private static void AddVisitors(StoreClientManager manager)
        {
            int day = StoreStation.GetDayCounter();
            if (IsOpen)
            {
                if (day >= ReturnDay && activeDay != day) manager.AddClient(CreateReturn(day));
                return;
            }
            if (day < FIRST_DAY || ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_ROLL_DAY, -1) == day) return;
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_ROLL_DAY, day);
            int tier = PickTier();
            if (tier <= 0 || !RNG.Roll(CHANCE)) return;
            manager.AddClient(CreateOffer(tier));
            Gsx.Log.Log("A tier " + tier + " buyer comes today for a made-to-order gun.");
        }

        /// <summary>A tier whose buyers come: its gun permit, or Vex's black market stream. 0 if none.</summary>
        internal static int PickTier()
        {
            var open = new List<int>();
            for (int n = 1; n <= 3; n++)
            {
                if (Progression.HasPermit(n) || Progression.IsShadyStream(n)) open.Add(n);
            }
            return open.Count == 0 ? 0 : open[RNG.GetRandomIntExculsive(0, open.Count)];
        }

        private static void AnnounceReturn()
        {
            if (IsOpen && ReturnDay == StoreStation.GetDayCounter() + 1)
                PlayerStore.Instance?.AddNightLog(Gsx.L("commission_nightlog"), Gsx.NIGHTLOG_NOTICE);
        }

        // ---- first visit: the order ---------------------------------------------------------------

        /// <summary>A game order of that tier, never a service or "best of its kind" one (mod orders: ModOrderPatch).</summary>
        internal static GunOrderData NewOrder(int tier)
        {
            for (int i = 0; i < 20; i++)
            {
                GunOrderData order = tier == 1 ? StoreClientListGun.GetRandomBasicOrder()
                    : tier == 2 ? StoreClientListGun.GetRandomMidOrder() : StoreClientListGun.GetRandomHighOrder();
                if (order != null && !order.isServiceOrder && !order.isBestOrder) return order;
            }
            return Workshop.CreateModOrder(tier);
        }

        private static bool Shady(int tier) => !Progression.HasPermit(tier);

        private static string BuyerName(int tier)
        {
            string key = tier == 1 ? "name_lower_level_citizen" : tier == 2 ? "name_mercenary" : "name_upper_level_citizen";
            string name = LocHelper.GetLocalizedClientName(key);
            return Shady(tier) ? Gsx.L("shady_buyer_name", name) : name;
        }

        private static string BuyerSprite(int tier) =>
            tier == 1 ? SpriteDict.GetRandomScavSpriteName() : tier == 2 ? SpriteDict.GetRandomMercSpriteName() : SpriteDict.GetRandomUpperSpriteName();

        internal static StoreClient CreateOffer(int tier)
        {
            tier = Progression.ClampTier(tier);
            GunOrderData order = NewOrder(tier);
            int deposit = order.baseReward * DEPOSIT_PERCENT / 100;

            StoreClient client = new StoreClient();
            client.identifier = OFFER_ID;
            client.displayName = BuyerName(tier);
            client.spriteName = BuyerSprite(tier);
            if (Shady(tier)) StoreClientFactionSetup.InitBlackMarket(client);
            else if (tier == 3) StoreClientFactionSetup.InitUpperLevelCitizen(client);
            else StoreClientFactionSetup.InitLowerLevelCitizen(client);   // the mercenary buyer too
            client.isBargainAvailable = false;
            // Dismissable like the game's gun buyers: sending him away is a refusal. If his lines never start
            // (DialogUIManager.StartDialogue refuses while another line runs), he must not block the day (PlayerStore.CanEndDay).
            client.dismissable = true;
            client.clientIntent = StoreClient.ClientIntent.DIALOGUE;

            string name = client.displayName;
            Dialogue terms = client.mainDialogue.SetText(name, Gsx.L("commission_offer_" + RNG.GetRandomInt(1, 3)))
                .NextDialogue().SetText(name, order.dialogText)
                .NextDialogue().SetText(name, Gsx.L("commission_offer_terms", deposit, DAYS));

            Dialogue accept = new Dialogue();
            accept.SetText("PLAYER", Gsx.L("commission_choice_accept")).NextDialogue()
                .SetText(name, Gsx.L("commission_accepted"))
                .SetEndAction(() => Leave(client));
            Dialogue refuse = new Dialogue();
            refuse.SetText("PLAYER", Gsx.L("commission_choice_refuse")).NextDialogue()
                .SetText(name, Gsx.L("commission_refused"))
                .SetEndAction(() => Leave(client));
            terms.AddChoice(DirectoryMaster.Item("$"), "", "", accept, () => Open(tier, order, deposit, client))
                .AddChoice(DirectoryMaster.Item("$"), "", "", refuse, () => { });
            return client;
        }

        private static void Leave(StoreClient client)
        {
            DialogUIManager.Instance.CurrentClientLeave();
        }

        private static void Open(int tier, GunOrderData order, int deposit, StoreClient client)
        {
            int day = StoreStation.GetDayCounter();
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_RETURN_DAY, day + DAYS);
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_TIER, tier);
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_BASE, order.baseReward);
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_DEPOSIT, deposit);
            ModHelper.SetModData(Gsx.MOD_ID, KEY_SPRITE, client.spriteName ?? "");
            ModHelper.SetModData(Gsx.MOD_ID, KEY_TEXT, order.dialogText ?? "");
            ModHelper.SetModData(Gsx.MOD_ID, KEY_MANDATORY, Encode(order.mandatoryRequirements));
            ModHelper.SetModData(Gsx.MOD_ID, KEY_BONUS, Encode(order.bonusRequirements));
            PlayerStore.Instance.ModCash(deposit);

            GameItem slip = DirectoryMaster.Item(SLIP_ID);
            FillSlip(slip, client.displayName, order, deposit, day + DAYS);
            GeneralHelper.SetItemOwned(slip, own: true);
            if (GraphUtils.TryAcceptAllMid(EmporiumEntry.Instance.frontInvinvElement, slip) > 0) Gsx.Give(slip);   // returns the count not placed
            Gsx.Log.Log("Commission open: tier " + tier + ", back on day " + (day + DAYS) + ", deposit " + deposit + ".");
        }

        // ---- second visit: the gun ----------------------------------------------------------------

        private static GunOrderData StoredOrder()
        {
            var order = new GunOrderData
            {
                tier = Progression.ClampTier(ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_TIER, 1)),
                baseReward = Math.Max(0, ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_BASE, 0)),   // whole price; the deposit comes off in OnDelivered
                dialogText = ModHelper.GetModData(Gsx.MOD_ID, KEY_TEXT, ""),
            };
            order.mandatoryRequirements.AddRange(Decode(ModHelper.GetModData(Gsx.MOD_ID, KEY_MANDATORY, "")));
            order.bonusRequirements.AddRange(Decode(ModHelper.GetModData(Gsx.MOD_ID, KEY_BONUS, "")));
            return order;
        }

        internal static StoreClient CreateReturn(int day)
        {
            GunOrderData order = StoredOrder();
            int tier = order.tier;
            StoreClient client = Progression.ExtraBuyer(tier, Shady(tier), Progression.SOURCE_COMMISSION, order);
            string sprite = ModHelper.GetModData(Gsx.MOD_ID, KEY_SPRITE, "");
            if (!string.IsNullOrEmpty(sprite)) client.spriteName = sprite;
            client.mainDialogue?.SetText(client.displayName, Gsx.L("commission_back"));
            active = order;
            activeDay = day;
            delivered = false;
            client.OnDismiss = (Action)Delegate.Combine(client.OnDismiss, (Action)(() => OnLeft(order)));
            Gsx.Log.Log("Commission: the tier " + tier + " buyer is back for the gun.");
            return client;
        }

        /// <summary>After GunOrderData.OnOrderAccepted paid the whole order: the deposit comes off the pay.</summary>
        public static void OnDelivered(GunOrderData order)
        {
            if (!IsActive(order)) return;
            delivered = true;
            int deposit = Math.Min(Deposit, Math.Max(0, Gsx.Cash));
            if (deposit > 0) PlayerStore.Instance.ModCash(-deposit);
            Close();
            Gsx.Log.Log("Commission delivered: " + deposit + " credits of deposit taken off the pay.");
        }

        private static void OnLeft(GunOrderData order)
        {
            if (order != active || delivered) return;
            int back = Math.Min(Deposit, Math.Max(0, Gsx.Cash));
            if (back > 0) PlayerStore.Instance.ModCash(-back);
            StoreUIManager.Instance?.Notify(Gsx.L("commission_failed", back));
            Close();
            Gsx.Log.Log("Commission not delivered: " + back + " credits of deposit taken back.");
        }

        private static void Close()
        {
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_RETURN_DAY, -1);
            foreach (GameItem item in EmporiumEntry.Instance.GetAllItems())
            {
                if (item != null && item.identifier == SLIP_ID) item.Destroy();
            }
        }

        // ---- the order slip -------------------------------------------------------------------------

        /// <summary>Built like the game's slip (MiscItemDirectory.Slip): a document read with a double click.</summary>
        private static GameItem CreateSlip()
        {
            GameItem slip = ItemDirectory.CreateEmptyItem(SLIP_ID).SetSpriteAndShape("Items/items_misc", "slip");
            slip.name = Gsx.L(SLIP_ID + "_name");
            slip.shortDescription = Gsx.L(SLIP_ID + "_desc");
            slip.SetGameItemType("DOCUMENT");
            slip.unitValue = 0L;
            slip.canActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => true;
            slip.mayActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => true;
            slip.onActivateSlotItemFunc = (GameItem item, GameInventory _, SlotMarker _) => PaperUIManager.Instance.OpenGeneralSlipUI(item);
            return slip;
        }

        private static void FillSlip(GameItem slip, string buyer, GunOrderData order, int deposit, int returnDay)
        {
            var body = new StringBuilder();
            body.Append(order.dialogText).Append("\n\n").Append(Gsx.L("commission_slip_required")).Append('\n');
            foreach (GunOrderRequirement r in order.mandatoryRequirements) body.Append("- ").Append(r.GetDisplayName()).Append('\n');
            if (order.bonusRequirements.Count > 0)
            {
                body.Append(Gsx.L("commission_slip_bonus")).Append('\n');
                foreach (GunOrderRequirement r in order.bonusRequirements)
                    body.Append("- ").Append(r.GetDisplayName()).Append("  +").Append(TabletUI.Credits(r.GetReward())).Append('\n');
            }
            body.Append('\n').Append(Gsx.L("commission_slip_terms", deposit, returnDay));
            string title = Gsx.L("commission_slip_title", buyer);
            slip.ModifyTag("SLIP_TITLE", state => state.Enable().SetString(title));
            slip.ModifyTag("SLIP_BODY", state => state.Enable().SetString(body.ToString()));
        }

        // ---- order in the save (mod data) ----------------------------------------------------------

        internal static string Encode(List<GunOrderRequirement> list)
        {
            var parts = new List<string>();
            foreach (GunOrderRequirement r in list)
                parts.Add(r.id + "," + r.value + "," + r.reward + "," + (r.isMustBeLargerThan ? 1 : 0) + "," + (r.isCaliber ? 1 : 0));
            return string.Join(";", parts);
        }

        internal static List<GunOrderRequirement> Decode(string text)
        {
            var list = new List<GunOrderRequirement>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string part in text.Split(';'))
            {
                string[] f = part.Split(',');
                if (f.Length != 5 || !int.TryParse(f[1], out int value) || !int.TryParse(f[2], out int reward)) continue;
                list.Add(new GunOrderRequirement { id = f[0], value = value, reward = reward, isMustBeLargerThan = f[3] == "1", isCaliber = f[4] == "1" });
            }
            return list;
        }
    }
}

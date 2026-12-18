using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>
    /// The Patron: an upper-level collector who calls once the store is bought out. He builds a collection in four
    /// circles, each opened by the store's total wealth (PlayerStore.GetTotalEstimatedValue, the calendar's figure):
    /// I three new guns of one maker, II two gold-inlaid guns of high style, III a new gun of each caliber of the series,
    /// IV a collector's piece. One piece per visit, every VISIT_DAYS days, announced on his list (a slip on the counter).
    /// He pays a best-of-its-kind order (market price + 50%, GunOrderData.GetTotalReward), so the circles make no money
    /// by themselves: a finished circle brings upper-level reputation and a collector's piece.
    /// Built on ModHook.OnGenerateCustomerNormal, OnHandlingNightlyServicesLate, the game's upper-level gun buyer and
    /// mod data; the extra checks of a piece run in the mod's existing order patches, for his order only.
    /// </summary>
    internal static class Patron
    {
        public const string CLIENT_ID = Gsx.MOD_ID + ".patron";
        public const string SLIP_ID = "gsx_patron_slip";
        public const int VISIT_DAYS = 5;
        public const int FIRST_DELAY = 2;   // days after the buyout: Joe Wild's deed visit comes first
        public static readonly int[] WORTH = { 15000, 40000, 100000, 175000 };   // 250k: ~220 days after the buyout at the wealth growth seen in saves
        public static readonly int[] REPUTATION = { 10, 15, 20, 25 };
        public static readonly string[] MAKERS = { Makers.REDBRIAR, "spacer", "meridian" };
        public static readonly int[] SERIES = { 22, 10, 12 };
        public const int STYLE_MIN = 90;
        public const string UPPER = "FACTION_UPPER_LEVEL";

        /// <summary>Circle (1-4) of each piece, in order.</summary>
        private static readonly int[] PIECES = { 1, 1, 1, 2, 2, 2, 3, 3, 4 };   // II the caliber series, III the gilded pair (harder)

        private static readonly string[] CROWN =
        {
            Guns.MALORIAN, Guns.GILDED_PISTOL,
            Guns.LANCET, Guns.STAMPEDE, Guns.BASTION,
        };

        private const string KEY_PAID_DAY = "patron_paid_day";   // first day seen with the store bought out
        private const string KEY_MET = "patron_met";
        private const string KEY_PIECE = "patron_piece";         // index in PIECES; PIECES.Length = collection done
        private const string KEY_NEXT_DAY = "patron_next_day";
        private const string KEY_ANNOUNCED = "patron_announced_day";
        private const string KEY_MAKER = "patron_maker";
        private const string KEY_MODELS = "patron_models";       // gun ids given in the current circle
        private const string KEY_GIFT = "patron_gift_pending";   // item id not placed yet (store full)

        private static GunOrderData active;
        private static int activeDay = -1;
        private static bool delivered;

        public static void Register()
        {
            ModHook.OnGenerateCustomerNormal += AddVisitors;
            ModHook.OnHandlingNightlyServicesLate += Announce;
            ModHook.OnGameLoadedInit += Forget;
            ModHook.OnNewGameStarted += OnNewGame;
        }

        public static void Unregister()
        {
            ModHook.OnGenerateCustomerNormal -= AddVisitors;
            ModHook.OnHandlingNightlyServicesLate -= Announce;
            ModHook.OnGameLoadedInit -= Forget;
            ModHook.OnNewGameStarted -= OnNewGame;
        }

        public static void RegisterItems(ModItemDirectory dir) => dir.Add(SLIP_ID, CreateSlip);

        private static void Forget()
        {
            active = null;
            activeDay = -1;
            delivered = false;
            PatronAuction.Forget();
        }

        private static void OnNewGame(string _) => Forget();

        // ---- state --------------------------------------------------------------------------------

        private static int GetInt(string key, int def) => ModHelper.GetModDataInt(Gsx.MOD_ID, key, def);
        private static void SetInt(string key, int value) => ModHelper.SetModDataInt(Gsx.MOD_ID, key, value);
        private static string GetStr(string key) => ModHelper.GetModData(Gsx.MOD_ID, key, "") ?? "";

        public static bool Met => ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_MET, false);
        public static int Piece => Math.Max(0, Math.Min(PIECES.Length, GetInt(KEY_PIECE, 0)));
        public static bool Done => Piece >= PIECES.Length;
        public static int PieceCount => PIECES.Length;
        public static int Circle => Done ? 4 : PIECES[Piece];
        public static int NextDay => GetInt(KEY_NEXT_DAY, -1);
        public static int Worth => PlayerStore.Instance != null ? PlayerStore.Instance.GetTotalEstimatedValue() : 0;

        internal static bool Bought => PlayerStore.Instance != null && PlayerStore.Instance.IsPropertyPaid;

        private static string Maker
        {
            get
            {
                string m = GetStr(KEY_MAKER);
                return m == CorporateSheet.FRONTIER || Array.IndexOf(MAKERS, m) >= 0 ? m : MAKERS[0];
            }
        }

        private static List<string> Models() => new List<string>(GetStr(KEY_MODELS).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>Position of the current piece in its circle (0-based) and the circle's size.</summary>
        private static (int index, int count) InCircle()
        {
            int c = Circle, index = 0, count = 0;
            for (int i = 0; i < PIECES.Length; i++)
            {
                if (PIECES[i] != c) continue;
                if (i < Piece) index++;
                count++;
            }
            return (index, count);
        }

        public static string Name => Gsx.L("patron_name");

        private const string Sprite = "maleUpper1";   // the same face in every game (the game's first upper-level portrait)

        // ---- visits -------------------------------------------------------------------------------

        private static bool Due(int day)
        {
            if (Done || day < NextDay) return false;
            return GetInt(KEY_ANNOUNCED, -1) == day || Worth >= WORTH[Circle - 1];
        }

        private static void AddVisitors(StoreClientManager manager)
        {
            if (!Bought || manager == null) return;
            GiveGift();
            int day = StoreStation.GetDayCounter();
            PatronAuction.AddVisitor(manager, day);   // the gallery's buyer, from the first closed circle
            if (!Progression.AnySigned) return;   // he deals with gunsmiths only: waits for the first contract
            int paid = GetInt(KEY_PAID_DAY, -1);
            if (paid < 0)
            {
                SetInt(KEY_PAID_DAY, day);
                return;
            }
            if (activeDay == day) return;   // already in today's list
            if (!Met)
            {
                if (day < paid + FIRST_DELAY) return;
                activeDay = day;
                manager.AddClient(CreateIntro());
                Gsx.Log.Log("The Patron comes to meet the owner today.");
                return;
            }
            if (!Due(day)) return;
            activeDay = day;
            manager.AddClient(CreateVisit(day));
            Gsx.Log.Log("The Patron comes today for piece " + (Piece + 1) + " (circle " + Circle + ").");
        }

        private static void Announce()
        {
            if (!Bought || !Met || PlayerStore.Instance == null) return;
            GiveGift();
            RefreshSlip();   // the day on his list follows a missed visit
            int tomorrow = StoreStation.GetDayCounter() + 1;
            PatronAuction.Night(tomorrow);
            if (Done || !Progression.AnySigned) return;
            if (tomorrow < NextDay || Worth < WORTH[Circle - 1] || GetInt(KEY_ANNOUNCED, -1) == tomorrow) return;
            SetInt(KEY_ANNOUNCED, tomorrow);   // he comes even if the wealth dips overnight
            PlayerStore.Instance.AddNightLog(Gsx.L("patron_nightlog"), Gsx.NIGHTLOG_NOTICE);
        }

        internal static StoreClient CreateIntro()
        {
            StoreClient client = new StoreClient();
            client.identifier = CLIENT_ID + "_intro";
            client.displayName = Name;
            client.spriteName = Sprite;
            StoreClientFactionSetup.InitUpperLevelCitizen(client);
            client.isBargainAvailable = false;
            client.dismissable = true;   // like the commission buyer: never blocks the end of the day
            client.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            Dialogue d = client.mainDialogue.SetText(client.displayName, Gsx.L("patron_intro_1"));
            for (int i = 2; i <= 5; i++) d = d.NextDialogue().SetText(client.displayName, Gsx.L("patron_intro_" + i));
            d.SetEndAction(delegate
            {
                try
                {
                    Meet();
                }
                catch (Exception e)
                {
                    Gsx.Log.Error("Patron: " + e);
                }
                DialogUIManager.Instance.CurrentClientLeave();
            });
            return client;
        }

        private static void Meet()
        {
            if (Met) return;
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_MET, true);
            ModHelper.SetModData(Gsx.MOD_ID, KEY_MAKER, MAKERS[RNG.GetRandomIntExculsive(0, MAKERS.Length)]);
            ModHelper.SetModData(Gsx.MOD_ID, KEY_MODELS, "");
            SetInt(KEY_PIECE, 0);
            SetInt(KEY_NEXT_DAY, StoreStation.GetDayCounter() + VISIT_DAYS);
            RefreshSlip();
            Gsx.Log.Log("Patron met: maker " + Maker + ", first visit on day " + NextDay + ".");
        }

        /// <summary>A best-of-its-kind order, with the stats or caliber the game can check itself.</summary>
        internal static GunOrderData OrderFor(int piece)
        {
            int circle = PIECES[Math.Max(0, Math.Min(PIECES.Length - 1, piece))];
            var order = new GunOrderData { tier = 3, isBestOrder = true, baseReward = 0, dialogText = AskText(circle, piece) };
            if (circle == 2)
            {
                order.mandatoryRequirements.Add(new GunOrderRequirement { id = "GUN_CALIBER_TAG", value = SeriesCaliber(piece), isCaliber = true });
            }
            else if (circle == 3)
            {
                order.mandatoryRequirements.Add(new GunOrderRequirement { id = "GUN_CURRENT_STYLE_TAG", value = STYLE_MIN - 1 });
            }
            return order;
        }

        private static int SeriesCaliber(int piece) => SERIES[Math.Max(0, Math.Min(SERIES.Length - 1, piece - Array.IndexOf(PIECES, 2)))];

        private static string MakerName(string maker)
        {
            string key = Makers.NameKey(maker);
            if (key != null) return Gsx.L(key);
            string vanilla = LocHelper.GetLocalizedClientName("corpo_name_" + maker);
            return maker == CorporateSheet.FRONTIER ? vanilla + " / " + Gsx.L(Makers.NameKey(Makers.REDBRIAR)) : vanilla;
        }

        /// <summary>The maker's guns, so the player knows what to bring.</summary>
        private static string[] ModelsOf(string maker)
        {
            string[] redbriar = { Guns.SLUG_GUN, Guns.HAND_CANNON, Guns.GILDED_PISTOL, Guns.SNUB_REVOLVER, Guns.STAMPEDE };
            switch (maker)
            {
                case "spacer": return new[] { "printed_gun", "handmade_pistol", "heavy_handmade_pistol", "double_barrel_shotgun", "decker_smg", "stinger_smg", Guns.POCKET_PISTOL, Guns.COMPACT_SMG };
                case "meridian": return new[] { "glock_receiver", "smg", "shotgun", Guns.MALORIAN };
                case CorporateSheet.FRONTIER: return redbriar.Concat(new[] { "revolver" }).ToArray();
                default: return redbriar;
            }
        }

        private static string AskText(int circle, int piece)
        {
            switch (circle)
            {
                case 1:
                    var left = new List<string>();
                    foreach (string id in ModelsOf(Maker))
                    {
                        if (!Models().Contains(id)) left.Add(PatronAuction.ItemName(id));
                    }
                    return Gsx.L("patron_ask_1", MakerName(Maker)) + " " + Gsx.L("patron_from", string.Join(", ", left));
                case 2: return Gsx.L("patron_ask_2", GunHelper.GetCaliberName(SeriesCaliber(piece)));
                case 3: return Gsx.L("patron_ask_3", STYLE_MIN - 1);
                default:
                    return Gsx.L("patron_ask_4_rare");
            }
        }

        internal static StoreClient CreateVisit(int day)
        {
            GunOrderData order = OrderFor(Piece);
            StoreClient client = StoreClientListGun.CreateULBuyer(order);
            client.identifier = CLIENT_ID;
            client.displayName = Name;
            client.spriteName = Sprite;
            client.tryInterceptDismiss = null;   // no melee weapon after his piece
            client.mainDialogue?.SetText(client.displayName, Gsx.L("patron_hello_" + RNG.GetRandomInt(1, 3)));
            active = order;
            activeDay = day;
            delivered = false;
            client.OnDismiss = (Action)Delegate.Combine(client.OnDismiss, (Action)(() => OnLeft(order)));
            return client;
        }

        // ---- the piece --------------------------------------------------------------------------------

        public static bool IsActive(GunOrderData order) => order != null && order == active;

        /// <summary>He is already in today's list (intro or visit).</summary>
        internal static bool HereToday => activeDay == StoreStation.GetDayCounter();

        private static bool Has(GameItem gun, string modId)
        {
            foreach (GameItem child in GraphUtils.FindAllChildrenType<GameItem>(gun))
            {
                if (child != null && child.identifier == modId) return true;
            }
            return false;
        }

        private static bool IsNew(GameItem gun) => GunFrameHelper.GetCondition(gun) == Cond.New;

        private static string MakerOf(GameItem gun) => gun.IsTag("manufacturer") ? gun.GetTagReadonly("manufacturer").GetString() : "";

        private static bool MatchesMaker(string current, string maker) =>
            current == maker || (maker == CorporateSheet.FRONTIER && current == Makers.REDBRIAR);

        /// <summary>What the game cannot check in the order (maker, condition, model, inlay): false when met.</summary>
        public static bool Refuses(GunOrderData order, GameItem gun)
        {
            if (!IsActive(order) || gun == null) return false;
            return Missing(gun) != null;
        }

        private static string Missing(GameItem gun)
        {
            switch (Circle)
            {
                case 1:
                    if (!MatchesMaker(MakerOf(gun), Maker)) return Gsx.L("patron_row_maker", MakerName(Maker));
                    if (!IsNew(gun)) return Gsx.L("patron_row_new");
                    return Models().Contains(gun.identifier) ? Gsx.L("patron_row_model") : null;
                case 2:
                    return IsNew(gun) ? null : Gsx.L("patron_row_new");
                case 3:
                    if (!Has(gun, GunMods.GOLD_INLAY)) return Gsx.L("patron_row_inlay");
                    return Models().Contains(gun.identifier) ? Gsx.L("patron_row_model") : null;
                default:
                    if (Array.IndexOf(CROWN, gun.identifier) < 0) return Gsx.L("patron_row_crown");
                    return IsNew(gun) ? null : Gsx.L("patron_row_new");
            }
        }

        /// <summary>Order screen line: his whole wish, met or not (GunOrderRowsPatch). Null for other orders.</summary>
        public static string OrderRow(GunOrderData order, GameItem gun, out bool met)
        {
            met = false;
            if (!IsActive(order)) return null;
            string missing = gun != null ? Missing(gun) : null;
            met = gun != null && missing == null;
            return missing ?? Gsx.L("patron_row_ok");
        }

        /// <summary>After GunOrderData.OnOrderAccepted paid the order (OrderDeliveredPatch).</summary>
        public static void OnDelivered(GunOrderData order)
        {
            if (!IsActive(order) || delivered) return;
            delivered = true;
            try
            {
                Advance();
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Patron: " + e);
            }
        }

        private static void Advance()
        {
            GameItem gun = GunOrderData.ResolveOrderGun();
            // He paid and took it: the piece counts even if the late check fails, or he would ask for it forever.
            if (gun == null || Missing(gun) != null) Gsx.Log.Warning("Patron: the gun given does not fill his piece (order check skipped?), counted anyway.");
            int circle = Circle;
            var models = Models();
            if (gun != null)
            {
                models.Add(gun.identifier);
                PatronAuction.Record(gun);
            }
            int next = Piece + 1;
            SetInt(KEY_PIECE, next);
            bool closed = next >= PIECES.Length || PIECES[next] != circle;
            ModHelper.SetModData(Gsx.MOD_ID, KEY_MODELS, closed ? "" : string.Join(",", models));
            SetInt(KEY_NEXT_DAY, StoreStation.GetDayCounter() + VISIT_DAYS);
            if (closed) CloseCircle(circle);
            RefreshSlip();
            Gsx.Log.Log("Patron: piece " + next + " of " + PIECES.Length + " given" + (closed ? ", circle " + circle + " closed." : "."));
        }

        private static void OnLeft(GunOrderData order)
        {
            if (order != active || delivered) return;
            try
            {
                SetInt(KEY_NEXT_DAY, StoreStation.GetDayCounter() + VISIT_DAYS);
                RefreshSlip();
                StoreUIManager.Instance?.Notify(Gsx.L("patron_later", NextDay));
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Patron: " + e);
            }
        }

        /// <summary>A finished circle: upper-level reputation and a collector's piece (crate, then the Crucible).</summary>
        private static void CloseCircle(int circle)
        {
            StoreReputation.ModReputation(UPPER, REPUTATION[circle - 1]);
            ModHelper.SetModData(Gsx.MOD_ID, KEY_GIFT, circle < 4 ? Crates.COLLECTOR : Crucible.ID);
            GiveGift();
            StoreUIManager.Instance?.Notify(Gsx.L("patron_circle_done", Roman(circle)));
        }

        private static string Roman(int n) => n == 4 ? "IV" : Gsx.Roman(n);

        /// <summary>Front counter or storage only: never the customer's table (Gsx.Give may use it, or destroy the item
        /// when the store is full). Not placed: kept for the next morning or night.</summary>
        internal static bool Place(GameItem item)
        {
            EmporiumEntry e = EmporiumEntry.Instance;
            if (item == null) return false;
            if (e != null)
            {
                GeneralHelper.SetItemOwned(item, own: true);
                if (GraphUtils.TryAcceptAllMid(e.frontInvinvElement, item) <= 0 || GraphUtils.TryAcceptAllMid(e.invElement, item) <= 0) return true;   // count not placed
            }
            item.Destroy();   // made for this call only: never left unplaced
            return false;
        }

        private static void GiveGift()
        {
            string id = GetStr(KEY_GIFT);
            if (string.IsNullOrEmpty(id) || EmporiumEntry.Instance == null) return;
            if (Place(Gsx.Make(id))) ModHelper.SetModData(Gsx.MOD_ID, KEY_GIFT, "");
            else Gsx.Log.Log("Patron: no room for his gift yet, kept for later.");
        }

        // ---- his list (a slip on the counter) ------------------------------------------------------

        /// <summary>Built like the game's slip (MiscItemDirectory.Slip), as the commission slip.</summary>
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

        internal static string SlipBody()
        {
            var body = new StringBuilder();
            if (Done)
            {
                body.Append(Gsx.L("patron_slip_done"));
                body.Append("\n\n").Append(PatronAuction.SlipEnd());
                return body.ToString();
            }
            (int index, int count) = InCircle();
            body.Append(Gsx.L("patron_slip_circle", Roman(Circle), index + 1, count)).Append("\n\n");
            body.Append(AskText(Circle, Piece)).Append("\n\n");
            body.Append(Gsx.L("patron_slip_next", Math.Max(NextDay, StoreStation.GetDayCounter()))).Append('\n');
            body.Append(Gsx.L("patron_slip_wait", WORTH[Circle - 1]));   // stays true as the wealth moves
            if (Circle < 4) body.Append('\n').Append(Gsx.L("patron_slip_after", Roman(Circle + 1), WORTH[Circle]));
            body.Append("\n\n").Append(PatronAuction.SlipEnd());
            return body.ToString();
        }

        /// <summary>Rewrites his list, or puts a new one on the front counter.</summary>
        internal static void RefreshSlip()
        {
            if (EmporiumEntry.Instance == null) return;
            string title = Gsx.L("patron_slip_title");
            string body = SlipBody();
            GameItem slip = null;
            foreach (GameItem item in EmporiumEntry.Instance.GetAllItems())
            {
                if (item != null && item.identifier == SLIP_ID) { slip = item; break; }
            }
            bool fresh = slip == null;
            if (fresh) slip = DirectoryMaster.Item(SLIP_ID);
            if (slip == null) return;
            slip.ModifyTag("SLIP_TITLE", state => state.Enable().SetString(title));
            slip.ModifyTag("SLIP_BODY", state => state.Enable().SetString(body));
            if (fresh) Place(slip);   // no room: a new one at the next refresh
        }

        // ---- debug (F9) ---------------------------------------------------------------------------

        internal static string Status() =>
            "Patron: bought " + Bought + ", met " + Met + ", piece " + Piece + "/" + PIECES.Length + " (circle " + Circle + "), next day "
            + NextDay + ", wealth " + Worth + ", maker " + Maker + ", models [" + GetStr(KEY_MODELS) + "]. " + PatronAuction.Status();

        internal static void DevSkipPiece()
        {
            if (!Met) Meet();
            if (Done) return;
            int circle = Circle;
            int next = Piece + 1;
            SetInt(KEY_PIECE, next);
            bool closed = next >= PIECES.Length || PIECES[next] != circle;
            if (closed)
            {
                ModHelper.SetModData(Gsx.MOD_ID, KEY_MODELS, "");
                CloseCircle(circle);
            }
            RefreshSlip();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Text;

namespace GunsmithExpansion
{
    /// <summary>
    /// Arming a faction. The Revolution, Security and the Black Market post gun lots on the store PC through the game's
    /// marketplace requests (StoreRequest: N of one gun, paid well under retail, faction reputation as the game pays it).
    /// A delivered lot costs reputation with that faction's enemy and adds to its total here (mod data).
    /// The game's faction gauges and operations are never touched.
    /// After the store is bought out, the faction armed the most comes by once: a letter and some standing, no ending.
    /// </summary>
    internal static class FactionArms
    {
        public const string REV = "FACTION_REVOLUTION", SEC = "FACTION_SECURITY", BM = "FACTION_BLACK_MARKET";
        public static readonly string[] FACTIONS = { REV, SEC, BM };
        private static readonly string[] KEYS = { "rev", "sec", "bm" };

        public const string LETTER_ID = "gsx_faction_letter";

        // Lots, [faction, rank - 1]: one gun the player can print or build at that rank, and how many.
        private static readonly string[,] LOT_GUN =
        {
            { Guns.POCKET_PISTOL, Guns.SERVICE_10, Guns.COMPACT_SMG },   // Revolution: cheap guns for the cells
            { Guns.LL_PISTOL, Guns.SERVICE_10, Guns.CARBINE },           // Security: issue sidearms and long guns
            { Guns.POCKET_PISTOL, Guns.SLUG_GUN, Guns.HAND_CANNON },     // Black Market: guns that resell
        };
        private static readonly int[] LOT_COUNT = { 4, 3, 2 };

        public const int PAY_PERCENT = 60;                     // of the guns' value: well below counter sales, roughly covering crafting costs
        private static readonly int[] REP_GAIN = { 8, 12, 16 }; // paid by the game (StoreRequest.DispenseReward)
        private static readonly int[] REP_LOSS = { 3, 5, 7 };  // with each enemy, raw
        public const int REP_FLOOR = -39;                      // never down to the -40 perks (blacklisted, alarm ignored)
        public const int MIN_REP_TO_OFFER = -20;
        public const int DURATION = 10;                        // days on the PC
        public const int COOLDOWN = 3;                         // days between two lots of one faction
        public const int OFFER_CHANCE = 20;                    // % a morning, per faction
        public const int FIRST_DAY = 10;

        public const int EPILOGUE_POINTS = 12;                 // lifetime points of the leading faction
        public const int EPILOGUE_LEAD = 4;                    // over the second
        public const int EPILOGUE_REP = 15;

        // Station talk: one night-log line the night after a faction's total reaches each step (mod text only).
        public static readonly int[] NEWS_POINTS = { 4, 8, EPILOGUE_POINTS };

        private const string K = "arms_";
        private const string KEY_OFFER_DAY = K + "offer_day";
        private const string KEY_NIGHT_DAY = K + "night_day";
        private const string KEY_EPILOGUE = K + "epilogue";            // 0 none, 1 coming, 2 done
        private const string KEY_EPILOGUE_FACTION = K + "epilogue_faction";
        private const string KEY_EPILOGUE_DAY = K + "epilogue_day";
        private const string KEY_EPILOGUE_QUEUED = K + "epilogue_queued_day";
        private const string KEY_LETTER_PENDING = K + "letter_pending";   // the letter found no room: given next morning

        private static string KeyOpen(int f) => K + KEYS[f] + "_open";           // rank of the open lot, 0 none
        private static string KeyDuration(int f) => K + KEYS[f] + "_duration";   // its days left, last seen
        private static string KeySeen(int f) => K + KEYS[f] + "_seen";           // day it was last seen
        private static string KeyNext(int f) => K + KEYS[f] + "_next";           // first day of the next offer
        private static string KeyTotal(int f) => K + KEYS[f] + "_total";
        private static string KeyNews(int f) => K + KEYS[f] + "_news";           // steps of NEWS_POINTS already told
        private static string KeyNewsDay(int f) => K + KEYS[f] + "_news_day";    // night to tell the next one, 0 none

        public static string RequestId(int f) => Gsx.MOD_ID + ".arms_" + KEYS[f];

        public static void Register()
        {
            ModHook.OnShutterOpenedEarly += OnMorning;
            ModHook.OnHandlingNightlyServicesEarly += OnNightEarly;
            ModHook.OnHandlingNightlyServicesLate += OnNightLate;
            ModHook.OnGenerateCustomerNormal += AddVisitor;
        }

        public static void Unregister()
        {
            ModHook.OnShutterOpenedEarly -= OnMorning;
            ModHook.OnHandlingNightlyServicesEarly -= OnNightEarly;
            ModHook.OnHandlingNightlyServicesLate -= OnNightLate;
            ModHook.OnGenerateCustomerNormal -= AddVisitor;
        }

        public static void RegisterItems(ModItemDirectory dir) => dir.Add(LETTER_ID, CreateLetter);

        private static int Get(string key, int fallback = 0) => ModHelper.GetModDataInt(Gsx.MOD_ID, key, fallback);
        private static void Set(string key, int value) => ModHelper.SetModDataInt(Gsx.MOD_ID, key, value);

        public static int Total(int f) => Math.Max(0, Get(KeyTotal(f)));
        public static int OpenRank(int f) => Get(KeyOpen(f));
        public static bool EpilogueDone => Get(KEY_EPILOGUE) == 2;
        public static int Winner => EpilogueDone ? Array.IndexOf(FACTIONS, ModHelper.GetModData(Gsx.MOD_ID, KEY_EPILOGUE_FACTION, "")) : -1;

        public static int Reputation(int f) =>
            f == 0 ? StoreReputation.GetRevReputation() : f == 1 ? StoreReputation.GetSecReputation() : StoreReputation.GetBMReputation();

        /// <summary>Enemies: Security for the Revolution and the Black Market; both of them for Security.</summary>
        public static int[] Enemies(int f) => f == 1 ? new[] { 0, 2 } : new[] { 1 };

        public static string GunOf(int f, int rank) => LOT_GUN[f, Progression.ClampTier(rank) - 1];
        public static int CountOf(int rank) => LOT_COUNT[Progression.ClampTier(rank) - 1];

        // ---- offers (morning) -------------------------------------------------------------------

        /// <summary>Ranks a faction can post: Vex's rank opens the guns; Security also wants the game's gun permit.</summary>
        public static List<int> OpenRanks(int f)
        {
            var ranks = new List<int>();
            if (PlayerStore.Instance == null || Reputation(f) < MIN_REP_TO_OFFER) return ranks;
            int tier = Progression.Tier;
            for (int n = 1; n <= 3; n++)
            {
                // Security's first lot is the non-lethal pistol: its chip is on Vex's board from her first visit.
                bool guns = f == 1 && n == 1 ? VexIntro.Introduced : tier >= n;
                if (guns && (f != 1 || Progression.HasPermit(n))) ranks.Add(n);
            }
            return ranks;
        }

        private static void OnMorning()
        {
            try
            {
                int day = StoreStation.GetDayCounter();
                if (day < FIRST_DAY || Get(KEY_OFFER_DAY, -1) == day) return;
                Set(KEY_OFFER_DAY, day);
                if (Get(KEY_LETTER_PENDING) == 1) GiveLetter(Winner);
                if (!NetworkUpgrade.IsMarketplaceRequestsUnlocked()) return;
                for (int f = 0; f < FACTIONS.Length; f++)
                {
                    if (OpenRank(f) > 0 || day < Get(KeyNext(f)) || !RNG.Roll(OFFER_CHANCE)) continue;
                    List<int> ranks = OpenRanks(f);
                    if (ranks.Count > 0) Post(f, ranks[RNG.GetRandomIntExculsive(0, ranks.Count)]);
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Faction arms (offers): " + e);
            }
        }

        private static readonly Dictionary<string, int> values = new Dictionary<string, int>();

        private static int ValueOf(string id)
        {
            if (!values.TryGetValue(id, out int v))
            {
                GameItem item = DirectoryMaster.Item(id);
                v = item != null ? (int)item.unitValue : 0;
                if (item != null) GraphUtils.DestroyIfUnplaced(item);
                values[id] = v;
            }
            return v;
        }

        public static int PayOf(int f, int rank) => ValueOf(GunOf(f, rank)) * CountOf(rank) * PAY_PERCENT / 100;

        private static string Requester(int f) =>
            f == 0 ? StoreRequestList.GetRandomCellName()
            : f == 1 ? LocHelper.GetLocalizedClientName("name_security_requisition_officer")
            : Gsx.L("shop_vex_name");

        /// <summary>Posts one lot on the PC. False if the game refuses it (marketplace locked, same id open).</summary>
        internal static bool Post(int f, int rank)
        {
            rank = Progression.ClampTier(rank);
            string gun = GunOf(f, rank);
            var request = new StoreRequest
            {
                id = RequestId(f),
                factionId = FACTIONS[f],
                title = Gsx.L("arms_" + KEYS[f] + "_title"),
                description = Gsx.L("arms_" + KEYS[f] + "_desc_" + rank) + " " + Gsx.L("arms_desc_note"),   // the game takes the first ones it finds
                requesterName = Requester(f),
                requiredItem = gun,
                requiredItemCount = CountOf(rank),
                useCustomItemName = true,   // the name is kept as text: the PC still reads it if the mod is gone
                requestedItem = GeneralHelper.GetDisplayNameFromID(gun),
                duration = DURATION,
                creditReward = PayOf(f, rank),
                reputationReward = REP_GAIN[rank - 1],
                isUnique = false,
            };
            if (!StoreRequest.CanActivateRequest(request)) return false;
            Set(KeyOpen(f), rank);   // before the game's call, which also refreshes the PC
            Set(KeyDuration(f), DURATION);
            Set(KeySeen(f), StoreStation.GetDayCounter());
            StoreRequest.ActivateRequest(request);
            Gsx.Log.Log("Faction arms: " + KEYS[f] + " posts " + request.requiredItemCount + " x " + gun + " (rank " + rank + ", "
                + request.creditReward + " credits).");
            return true;
        }

        private static StoreRequest FindRequest(int f)
        {
            List<StoreRequest> list = PlayerStore.Instance?.storeRequests;
            if (list == null) return null;
            string id = RequestId(f);
            foreach (StoreRequest r in list)
            {
                if (r != null && r.id == id) return r;
            }
            return null;
        }

        // ---- night: delivered lots ------------------------------------------------------------------

        private static void OnNightEarly()
        {
            try
            {
                int day = StoreStation.GetDayCounter();
                if (Get(KEY_NIGHT_DAY, -1) == day) return;
                for (int f = 0; f < FACTIONS.Length; f++)
                {
                    try
                    {
                        TellNews(f, day);
                        CheckLot(f, day);
                    }
                    catch (Exception e)
                    {
                        Gsx.Log.Error("Faction arms (lot " + KEYS[f] + "): " + e);
                    }
                }
                Set(KEY_NIGHT_DAY, day);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Faction arms (lots): " + e);
            }
        }

        /// <summary>The game removes a request only when it is filled (StoreRequest.FillRequest) or at day start once its
        /// days are spent (StoreStation.StartDay). Gone with two days or more left, seen last night: delivered.</summary>
        private static void CheckLot(int f, int day)
        {
            int rank = OpenRank(f);
            if (rank <= 0) return;
            StoreRequest request = FindRequest(f);
            if (request != null)
            {
                Set(KeyDuration(f), request.duration);
                Set(KeySeen(f), day);
                return;
            }
            bool delivered = Get(KeyDuration(f)) >= 2 && Get(KeySeen(f), -1) >= day - 1;
            Set(KeyOpen(f), 0);
            Set(KeyNext(f), day + 1 + COOLDOWN);
            if (delivered) OnDelivered(f, Progression.ClampTier(rank));
            else Gsx.Log.Log("Faction arms: " + KEYS[f] + "'s lot expired.");
        }

        internal static void OnDelivered(int f, int rank)
        {
            Set(KeyTotal(f), Total(f) + rank);
            foreach (int e in Enemies(f))
            {
                int loss = Math.Min(REP_LOSS[rank - 1], Math.Max(0, Reputation(e) - REP_FLOOR));
                if (loss > 0) StoreReputation.ModReputationRaw(FACTIONS[e], -loss, false);
            }
            PlayerStore.Instance?.AddNightLog(Gsx.L("arms_" + KEYS[f] + "_nightlog"), Gsx.NIGHTLOG_NOTICE);
            if (NewsStep(Total(f)) > Get(KeyNews(f)) && Get(KeyNewsDay(f)) == 0) Set(KeyNewsDay(f), StoreStation.GetDayCounter() + 1);
            Gsx.Log.Log("Faction arms: " + KEYS[f] + " lot delivered (rank " + rank + "), total " + Total(f) + ".");
        }

        /// <summary>How many steps of NEWS_POINTS a total has reached.</summary>
        public static int NewsStep(int total)
        {
            int step = 0;
            while (step < NEWS_POINTS.Length && total >= NEWS_POINTS[step]) step++;
            return step;
        }

        /// <summary>The night after a step is reached: the highest new step's line (one line, even if two were passed).</summary>
        private static void TellNews(int f, int day)
        {
            int due = Get(KeyNewsDay(f));
            if (due == 0 || day < due) return;
            Set(KeyNewsDay(f), 0);
            int step = NewsStep(Total(f));
            if (step <= Get(KeyNews(f))) return;
            Set(KeyNews(f), step);
            PlayerStore.Instance?.AddNightLog(Gsx.L("arms_" + KEYS[f] + "_news_" + step), Gsx.NIGHTLOG_NOTICE);
            Gsx.Log.Log("Faction arms: " + KEYS[f] + " news, step " + step + ".");
        }

        private static void OnNightLate()
        {
            try
            {
                CheckEpilogue();
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Faction arms (night): " + e);
            }
        }

        // ---- after the buyout: the epilogue ---------------------------------------------------------

        /// <summary>Leading faction by lifetime points, or -1 (too few, or too close to the second).</summary>
        public static int Leader()
        {
            int best = -1, bestPoints = 0, second = 0;
            for (int f = 0; f < FACTIONS.Length; f++)
            {
                int p = Total(f);
                if (p > bestPoints) { second = bestPoints; bestPoints = p; best = f; }
                else if (p > second) second = p;
            }
            return best >= 0 && bestPoints >= EPILOGUE_POINTS && bestPoints - second >= EPILOGUE_LEAD ? best : -1;
        }

        private static void CheckEpilogue()
        {
            PlayerStore store = PlayerStore.Instance;
            if (store == null || !store.IsPropertyPaid || Get(KEY_EPILOGUE) != 0) return;
            int f = Leader();
            if (f < 0) return;
            Set(KEY_EPILOGUE, 1);
            ModHelper.SetModData(Gsx.MOD_ID, KEY_EPILOGUE_FACTION, FACTIONS[f]);
            Set(KEY_EPILOGUE_DAY, StoreStation.GetDayCounter() + 1);
            store.AddNightLog(Gsx.L("arms_epilogue_nightlog_" + KEYS[f]), Gsx.NIGHTLOG_GOOD);
            Gsx.Log.Log("Faction arms: " + KEYS[f] + " comes tomorrow (epilogue).");
        }

        private static void AddVisitor(StoreClientManager manager)
        {
            try
            {
                int day = StoreStation.GetDayCounter();
                if (Get(KEY_EPILOGUE) != 1 || day < Get(KEY_EPILOGUE_DAY) || Get(KEY_EPILOGUE_QUEUED, -1) == day) return;
                int f = Array.IndexOf(FACTIONS, ModHelper.GetModData(Gsx.MOD_ID, KEY_EPILOGUE_FACTION, ""));
                if (f < 0) return;
                Set(KEY_EPILOGUE_QUEUED, day);
                manager.AddClient(CreateEpilogue(f));
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Faction arms (visitor): " + e);
            }
        }

        public const int EPILOGUE_LINES = 3;

        internal static StoreClient CreateEpilogue(int f)
        {
            var client = new StoreClient();
            client.identifier = Gsx.MOD_ID + ".arms_epilogue";
            if (f == 0)
            {
                client.displayName = StoreRequestList.GetRandomCellName();
                client.spriteName = SpriteDict.GetRandomRevSpriteName();
                StoreClientFactionSetup.InitRev(client);
            }
            else if (f == 1)
            {
                client.displayName = LocHelper.GetLocalizedClientName("name_security_requisition_officer");
                client.spriteName = SpriteDict.GetRandomSecSpriteName();
                StoreClientFactionSetup.InitSecurity(client);
            }
            else
            {
                ArmoryRecipes.Prepare();   // Vex's portrait
                client.displayName = Gsx.L("shop_vex_name");
                client.spriteName = VexIntro.SPRITE_KEY;
                StoreClientFactionSetup.InitBlackMarket(client);
            }
            client.nonShootable = true;
            client.isBargainAvailable = false;
            client.dismissable = false;   // says its piece, like Vex's first visit
            client.clientIntent = StoreClient.ClientIntent.DIALOGUE;

            string name = client.displayName;
            Dialogue d = client.mainDialogue.SetText(name, Gsx.L("arms_epilogue_" + KEYS[f] + "_1"));
            for (int i = 2; i <= EPILOGUE_LINES; i++) d = d.NextDialogue().SetText(name, Gsx.L("arms_epilogue_" + KEYS[f] + "_" + i));
            d.SetEndAction(delegate
            {
                try
                {
                    Reward(f);
                }
                catch (Exception e)
                {
                    Gsx.Log.Error("Faction arms (epilogue): " + e);
                }
                client.dismissable = true;
                DialogUIManager.Instance.CurrentClientLeave();
            });
            return client;
        }

        private static void Reward(int f)
        {
            if (Get(KEY_EPILOGUE) == 2) return;
            Set(KEY_EPILOGUE, 2);
            ModHelper.SetModData(Gsx.MOD_ID, KEY_EPILOGUE_FACTION, FACTIONS[f]);
            StoreReputation.ModReputationRaw(FACTIONS[f], EPILOGUE_REP);
            GiveLetter(f);
            Gsx.Log.Log("Faction arms: epilogue of " + KEYS[f] + " (+" + EPILOGUE_REP + " reputation, letter).");
        }

        // ---- the letter (the game's slip, like the commission slip) ----------------------------------

        /// <summary>Into the store's own grids, never the front counter (the game clears it every night).</summary>
        private static void GiveLetter(int f)
        {
            if (f < 0) return;
            GameItem letter = DirectoryMaster.Item(LETTER_ID);
            if (letter == null) return;
            FillLetter(letter, f);
            GeneralHelper.SetItemOwned(letter, own: true);
            EmporiumEntry e = EmporiumEntry.Instance;
            bool placed = false;
            if (e != null)
            {
                foreach (GraphNodeStorage node in new GraphNodeStorage[] { e.backInvinvElement, e.invElement, e.showcaseElement })
                {
                    // TryAcceptAll returns what it could not place: 0 = placed.
                    if (node != null && GraphUtils.CanAccept(node, letter) && GraphUtils.TryAcceptAll(node, letter) == 0 && letter.parentInventory != null)
                    {
                        placed = true;
                        break;
                    }
                }
            }
            if (!placed && letter.parentInventory == null) letter.Destroy();   // given again next morning
            Set(KEY_LETTER_PENDING, placed ? 0 : 1);
        }

        private static GameItem CreateLetter()
        {
            GameItem slip = ItemDirectory.CreateEmptyItem(LETTER_ID).SetSpriteAndShape("Items/items_misc", "slip");
            slip.name = Gsx.L(LETTER_ID + "_name");
            slip.shortDescription = Gsx.L(LETTER_ID + "_desc");
            slip.SetGameItemType("DOCUMENT");
            slip.unitValue = 0L;
            slip.canActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => true;
            slip.mayActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => true;
            slip.onActivateSlotItemFunc = (GameItem item, GameInventory _, SlotMarker _) => PaperUIManager.Instance.OpenGeneralSlipUI(item);
            return slip;
        }

        private static void FillLetter(GameItem letter, int f)
        {
            string title = Gsx.L("arms_letter_title_" + KEYS[f]);
            string body = Gsx.L("arms_letter_body_" + KEYS[f]);
            letter.ModifyTag("SLIP_TITLE", state => state.Enable().SetString(title));
            letter.ModifyTag("SLIP_BODY", state => state.Enable().SetString(body));
        }

        // ---- F9 -----------------------------------------------------------------------------------------

        internal static void DevPostAll()
        {
            for (int f = 0; f < FACTIONS.Length; f++)
            {
                if (OpenRank(f) > 0) continue;
                List<int> ranks = OpenRanks(f);
                if (ranks.Count > 0) Post(f, ranks[ranks.Count - 1]);
            }
        }

        internal static void DevAddPoints(int f, int points)
        {
            Set(KeyTotal(f), Total(f) + points);
            if (NewsStep(Total(f)) > Get(KeyNews(f))) Set(KeyNewsDay(f), StoreStation.GetDayCounter());   // told this night
        }

        /// <summary>The epilogue letter of the leading faction (the first one without a leader), nothing else of the epilogue.</summary>
        internal static void DevLetter() => GiveLetter(Math.Max(0, Leader()));

        internal static string DevReport()
        {
            var sb = new StringBuilder("Faction arms:");
            for (int f = 0; f < FACTIONS.Length; f++)
            {
                sb.Append("\n").Append(KEYS[f]).Append(": open rank ").Append(OpenRank(f)).Append(", total ").Append(Total(f)).Append(", reputation ").Append(Reputation(f))
                    .Append(", ranks ").Append(string.Join("/", OpenRanks(f)));
            }
            sb.Append("\nleader ").Append(Leader()).Append(", epilogue ").Append(Get(KEY_EPILOGUE)).Append(", marketplace ")
                .Append(PlayerStore.Instance != null && NetworkUpgrade.IsMarketplaceRequestsUnlocked());
            return sb.ToString();
        }
    }
}

using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>FR1-ES, the smart pistol with a foul-mouthed AI. Marco sells it cheap; it is stolen (StolenHelper heat) and
    /// talks in its own bubble above the gun (pick-up, drop, counter, display case, sale, idle, Security). Silent until it
    /// belongs to the player. Lines: keys fries_&lt;kind&gt;_&lt;n&gt;, "|" splits bubbles.</summary>
    internal static class Fries
    {
        public const string ID = Guns.FRIES;
        public const string SELLER_ID = Gsx.MOD_ID + ".fries_seller";

        private const string KEY_AWAKE = "fries_awake";
        private const string KEY_MOVES = "fries_moves";
        private const string KEY_SELLER_DAY = "fries_seller_day";
        private const string KEY_INSULTS = "fries_insults";
        private const string KEY_INSULTS_DAY = "fries_insults_day";

        private const int SELLER_MIN_DAY = 6;
        /// <summary>Days before he can return, only when the player has no FR1-ES left. Stolen guns resell at full
        /// value, so this caps the income.</summary>
        private const int SELLER_RETURN_DAYS = 12;
        private const int SELLER_CHANCE = 8;
        private const int SELLER_CHANCE_PER_DAY = 2;
        /// <summary>His price cut (the game adds its own 25% stolen-goods cut).</summary>
        private const int SELLER_DISCOUNT = -30;
        private const int MOVES_SAID_EVERY = 7;
        private const int ANNOYED_MOVES = 4;
        private const float ANNOYED_WINDOW = 25f;
        /// <summary>Chances (%) of a word on pick-up and put-down; low so the bubble does not hide the counter.</summary>
        private const int PICKUP_CHANCE = 33, PLACED_CHANCE = 30;

        private static readonly Dictionary<string, int> LINES = new Dictionary<string, int>
        {
            { "pickup", 8 }, { "moves", 3 }, { "annoyed", 4 }, { "placed", 6 }, { "showcase", 4 },
            { "client", 8 }, { "refused", 4 }, { "sold", 4 }, { "idle", 16 }, { "security", 4 }, { "hover", 8 },
            { "trash", 6 }, { "binned", 6 }, { "rescued", 4 },
        };

        private static readonly List<System.WeakReference<GameItem>> guns = new List<System.WeakReference<GameItem>>();
        private static readonly Dictionary<string, int> lastPick = new Dictionary<string, int>();
        private static readonly Queue<float> recentMoves = new Queue<float>();
        private static bool dropHandled;
        /// <summary>Last seen in the trash: the next drop elsewhere is a rescue.</summary>
        private static bool binned;

        public static void Register()
        {
            ModHook.OnGenerateCustomerNormal += AddSeller;
            ModHook.OnCreateTooltipLate += AddHoverLine;
            ModHook.OnGameLoadedLate += Reset;
            ModHook.OnNewGameStarted += ResetNewGame;   // a new game raises OnNewGameStarted, never OnGameLoadedLate (NewGameData)
            ModHook.OnWakingUpLate += FriesVoice.Rest;
            MarcoPortrait.Register();
        }

        private static void ResetNewGame(string _) => Reset();

        /// <summary>Static state is per game: a gun binned in another save is no rescue here.</summary>
        private static void Reset()
        {
            binned = false;
            dropHandled = false;
            recentMoves.Clear();
            FriesVoice.Rest();
        }

        /// <summary>Silent until the gun is the player's: Marco's copy on his table stays quiet.</summary>
        private static bool Speaks(GameItem item) => Is(item) && Awake && GeneralHelper.IsItemOwned(item);

        public static void Unregister()
        {
            ModHook.OnGenerateCustomerNormal -= AddSeller;
            ModHook.OnCreateTooltipLate -= AddHoverLine;
            ModHook.OnGameLoadedLate -= Reset;
            ModHook.OnNewGameStarted -= ResetNewGame;
            ModHook.OnWakingUpLate -= FriesVoice.Rest;
            MarcoPortrait.Unregister();
            FriesVoice.Shutdown();
        }

        public static GameItem Track(GameItem gun)
        {
            guns.RemoveAll(w => !w.TryGetTarget(out GameItem g) || g == null);
            guns.Add(new System.WeakReference<GameItem>(gun));
            FriesVoice.Ensure();
            return gun;
        }

        public static bool Is(GameItem item) => FriesSoul.Is(item);   // her body, or any weapon holding her chip

        public static bool Awake => ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_AWAKE, false);

        public static GameItemElement Visible()
        {
            if (ScreenOpen()) return null;
            foreach (System.WeakReference<GameItem> w in guns)
            {
                if (w.TryGetTarget(out GameItem g) && g is GameItemElement e && Is(e) && IsShown(e) && GeneralHelper.IsItemOwned(e)) return e;
            }
            return null;
        }

        public static IEnumerable<GameItemElement> Owned()
        {
            foreach (System.WeakReference<GameItem> w in guns)
            {
                if (w.TryGetTarget(out GameItem g) && g is GameItemElement e && !e.IsDestroyed() && e.handler != null && Is(e) && GeneralHelper.IsItemOwned(e)) yield return e;
            }
        }

        /// <summary>On screen = placed and drawn (the game's test for animated items). An "open window" test would keep it
        /// silent at counters and shelves. A closed container hides its content.</summary>
        public static bool IsShown(GameItem item)
        {
            if (!(item is GameItemElement e) || e.IsDestroyed() || e.parentInventory == null || e.handler == null) return false;
            return e.handler.gameObject.activeInHierarchy;
        }

        /// <summary>A game screen is open over the store (reports, phone, PC, papers...). The bubble sits on the overlay
        /// root, above them, so it must hide. The panels EmporiumEntry.LeaveStore closes, the two reports, menus, map and inspection.</summary>
        public static bool ScreenOpen() =>
            Up(StartOfDayUIManager.Instance?.UIPanel) || Up(EndOfDayUIManager.Instance?.UI) || Up(AdvCalendarUIManager.Instance?.UIPanel)
            || Up(PhoneUIManager.Instance?.phonePanel) || Up(PCUIManager.Instance?.panel) || Up(ReputationUIManager.Instance?.uiPanel)
            || Up(ClienteleUIManager.Instance?.panel) || Up(PaperUIManager.Instance?.panel) || Up(HandnoteUIManager.Instance?.panel)
            || Up(MultiPageUIManager.Instance?.panel) || Up(RecordUIManager.Instance?.UIPanel) || Up(LogUIManager.Instance?.UIPanel)
            || Up(ChemScannerUIManager.Instance?.panel) || Up(WaterScannerUIManager.Instance?.panel) || Up(WaterStripUIManager.Instance?.panel)
            || Up(ChemFinisherUIManager.Instance?.UIPanel) || Up(PlantAnalyserUIManager.Instance?.UIPanel) || Up(RecorderUIManager.Instance?.UIPanel)
            || Up(ExchangeUIManager.Instance?.panel) || Up(LabelerUIManager.Instance?.panel) || Up(LabelerBlueUIManager.Instance?.panel)
            || Up(WildUIManager.Instance?.panel) || Up(StoreUIManager.Instance?.escapeUIManager?.menuPanel)
            || Up(StoreUIManager.Instance?.confirmPanelUIManager?.panel) || Up(GameOptionUIManager.Instance?.optionPanel)
            || Up(DialogSettingUIManager.Instance?.optionPanel) || Up(GameOverUIManager.Instance?.uiPanel)
            || Up(GenericConfirmationUIManager.Instance?.panel) || Up(LoanPanelUIManager.Instance?.panel) || Up(MapUIManager.Instance?.mapPanel)
            || Up(ModUIManager.Instance?.panel) || Up(NewsUIManager.Instance?.uiGameObject) || Up(NotebookUIManager.Instance?.panelObject)
            || Up(ScratcherUIManager.Instance?.ui) || Up(CommissaryUIManager.Instance?.panel) || Up(InspectionUIManager.Instance?.panel);

        private static bool Up(GameObject panel) => panel != null && panel.activeInHierarchy;

        /// <summary>The store's trash can (EmporiumEntry.trashcan). Emptied at night only with the janitorial service,
        /// so its lines never promise the bin truck.</summary>
        private static GameItemElement Trashcan => EmporiumEntry.Instance?.trashcan as GameItemElement;

        public static bool InTrash(GameItem item)
        {
            GameItem can = EmporiumEntry.Instance?.trashcan;
            if (item == null || can == null || item.parentInventory == null) return false;
            return GraphUtils.FindParentType<GameItem>(item, p => p == can) != null;
        }

        /// <summary>The gun in the trash can while the can is on screen: it complains from in there.</summary>
        public static GameItemElement Binned()
        {
            GameItemElement can = Trashcan;
            if (can == null || !IsShown(can) || ScreenOpen()) return null;
            foreach (System.WeakReference<GameItem> w in guns)
            {
                if (w.TryGetTarget(out GameItem g) && g is GameItemElement e && !e.IsDestroyed() && InTrash(e) && GeneralHelper.IsItemOwned(e)) return e;
            }
            return null;
        }

        // ---- what it says -----------------------------------------------------------------------

        /// <summary>A random line of a kind, never the same one twice in a row.</summary>
        public static string Line(string kind, params object[] args)
        {
            int count = LINES.TryGetValue(kind, out int n) ? n : 1;
            int last = lastPick.TryGetValue(kind, out int l) ? l : 0;
            int pick = RNG.GetRandomInt(1, count);
            if (count > 1 && pick == last) pick = pick % count + 1;
            lastPick[kind] = pick;
            return Gsx.L("fries_" + kind + "_" + pick, args);
        }

        public static void Say(GameItem gun, string kind, bool interrupt = false, params object[] args)
        {
            if (!Awake || !(gun is GameItemElement e) || ScreenOpen()) return;
            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            bool dragged = drag != null && drag.IsDraggingItem && drag.GetCurrentItem() == gun;
            GameItemElement anchor = null;
            if (!dragged && !IsShown(gun))
            {
                // shut in a closed container: nobody hears it, except from the trash can (the bubble on the can)
                if (!InTrash(gun) || Trashcan == null || !IsShown(Trashcan)) return;
                anchor = Trashcan;
            }
            FriesVoice.Say(e, Line(kind, args), interrupt, anchor);
        }

        public static void OnPickedUp(GameItem item)
        {
            if (!Speaks(item)) return;
            if (InTrash(item)) binned = true;   // a save loaded with it in the trash: taking it out is a rescue too
            int moves = ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_MOVES, 0) + 1;
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_MOVES, moves);
            float now = Time.realtimeSinceStartup;
            recentMoves.Enqueue(now);
            while (recentMoves.Count > 0 && now - recentMoves.Peek() > ANNOYED_WINDOW) recentMoves.Dequeue();

            if (recentMoves.Count >= ANNOYED_MOVES)
            {
                recentMoves.Clear();
                Say(item, "annoyed", true);
            }
            else if (moves % MOVES_SAID_EVERY == 0)
            {
                Say(item, "moves", true, moves);
            }
            else if (!FriesVoice.Talking && RNG.Roll(PICKUP_CHANCE))
            {
                Say(item, "pickup");
            }
        }

        public static void BeginDrop() => dropHandled = false;

        /// <summary>After a drop: "put down" unless the counter or display case already spoke; always speaks for the trash.</summary>
        public static void OnDropped(GameItem item)
        {
            if (!Speaks(item) || item.parentInventory == null) return;
            if (InTrash(item))
            {
                binned = true;
                if (!dropHandled) Say(item, "trash", true);
                return;
            }
            bool rescued = binned;
            binned = false;
            if (dropHandled) return;
            if (rescued) Say(item, "rescued", true);
            else if (RNG.Roll(PLACED_CHANCE)) Say(item, "placed", true);
        }

        public static void OnCounter(GameItem item)
        {
            if (!Speaks(item)) return;
            StoreClient client = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint();
            if (client == null || client.identifier == SELLER_ID) return;
            dropHandled = true;
            if (client.clientIntent == StoreClient.ClientIntent.INSPECTION)
            {
                Say(item, "security", true);
                return;
            }
            bool buyer = client.clientIntent == StoreClient.ClientIntent.BUY || client.clientIntent == StoreClient.ClientIntent.SELLNBUY;
            if (buyer && !client.IsClientBuyingThisItem(item))
            {
                Say(item, "refused", true);
                return;
            }
            CountInsult();
            Say(item, "client", true);
        }

        public static void OnShowcase(GameItem item)
        {
            if (!Speaks(item)) return;
            dropHandled = true;
            Say(item, "showcase", true);
        }

        public static void OnSold(GameItem item)
        {
            if (!Is(item) || !Awake) return;
            Say(item, "sold", true);
        }

        public static int InsultsToday =>
            ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_INSULTS_DAY, -1) == StoreStation.GetDayCounter() ? ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_INSULTS, 0) : 0;

        private static void CountInsult()
        {
            int today = StoreStation.GetDayCounter();
            int count = InsultsToday + 1;
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_INSULTS_DAY, today);
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_INSULTS, count);
        }

        public static void WakeUp(GameItemElement gun)
        {
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_AWAKE, true);
            FriesVoice.Say(gun, Gsx.L("fries_wake"), true, canHush: false);
            Gsx.Log.Log("FR1-ES woke up.");
        }

        internal static bool AnyOwned()
        {
            foreach (GameItemElement _ in Owned()) return true;
            return false;
        }

        /// <summary>A quip under the item's tooltip, the same for a few seconds (the tooltip is rebuilt often).</summary>
        private static void AddHoverLine(RichTextBuilder builder, GameItem item)
        {
            FriesVoice.OnTooltip(item);
            if (!Speaks(item) || builder == null) return;
            int pick = (int)(Time.realtimeSinceStartup / 6f) % LINES["hover"] + 1;
            builder.AddLine(Gsx.L("fries_hover_" + pick), color: RenderHandler.ColorPalette.LightOrange, italic: true);
        }

        // ---- Marco, the seller --------------------------------------------------------------------

        private static void AddSeller(StoreClientManager manager)
        {
            PlayerStore store = PlayerStore.Instance;
            if (store == null || !store.isStolenItemIntroduced) return;
            int day = StoreStation.GetDayCounter();
            int last = ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_SELLER_DAY, -1);
            int from = last < 0 ? SELLER_MIN_DAY : last + SELLER_RETURN_DAYS;
            if (day < from) return;
            if (last >= 0 && PlayerHasFries()) return;
            if (FriesTrouble.RefundPending) return;   // the buyer may bring it back first
            if (FriesStory.MarcoAway) return;          // it went back to the corpo: Marco is done with this shop
            if (!RNG.Roll(SELLER_CHANCE + SELLER_CHANCE_PER_DAY * (day - from))) return;
            // He only comes if the player can pay him (checked again when he walks in).
            int price = SellerPrice();
            if (Gsx.Cash < price)
            {
                Gsx.Log.Log($"Marco stays away today: FR1-ES costs {price}, the player has {Gsx.Cash}.");
                return;
            }
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_SELLER_DAY, day);   // his last visit
            manager.AddClient(CreateSeller(returning: last >= 0,
                onBroke: () => ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_SELLER_DAY, last)));
            Gsx.Log.Log(last >= 0 ? "Marco comes back today with another FR1-ES." : "Marco comes today with FR1-ES.");
        }

        /// <summary>The player's price for his FR1-ES: a throwaway copy with the buying features the game adds on the
        /// counter (addiction, Awful Negotiator, his cut, the stolen cut). Perfumes only lower it.</summary>
        private static int SellerPrice()
        {
            GameItem probe = Guns.Make(ID, ItemFeatureList.EquipmentCondition.Good);
            if (probe == null) return int.MaxValue;
            if (PlayerStore.Instance.isStolenItemIntroduced) StolenHelper.InitStolenItem(probe);
            if (HealthData.HasAnyAddiction() && PlayerStore.Instance.healthData.GetTotalAddictionPenalty() != 0)
                probe.AddItemFeature(ItemFeatureList.AddictionBuyPenalty());
            if (StartingPerk.IsAwfulNegotiator()) probe.AddItemFeature(ItemFeatureList.AwfulNegotiatorBuyPenalty());
            probe.AddItemFeature(ItemFeatureList.Discount(SELLER_DISCOUNT));
            StolenHelper.ApplyStolenDiscount(probe);
            int price = (int)probe.GetNegociatedValue();
            probe.Destroy();
            return price;
        }

        private static bool PlayerHasFries()
        {
            if (EmporiumEntry.Instance == null) return false;
            // a body (empty or not), her chip or a weapon holding it
            return EmporiumEntry.Instance.GetAllItems().Exists(i => i != null && (i.identifier == ID || i.identifier == FriesStory.CHIP_ID || i.IsTag(FriesSoul.DISK)));
        }

        /// <summary>Marco with the stolen gun on the counter, built like the game's lucky scavenger. If the player spent the
        /// money before he walks in, he says so and leaves; onBroke undoes the visit so he can come another day.</summary>
        public static StoreClient CreateSeller(bool returning = false, System.Action onBroke = null)
        {
            StoreClient s = new StoreClient();
            s.identifier = SELLER_ID;
            s.displayName = Gsx.L("fries_seller_name");
            s.clientFaction = "FACTION_LOWER_LEVEL";
            StoreClientFactionSetup.InitScav(s);
            // his own portrait (MarcoPortrait); if it cannot be built, a man of the scavenger pool (it mixes both)
            s.spriteName = MarcoPortrait.Prepare() ? MarcoPortrait.KEY : SpriteDict.GetRandomScavMaleSpriteName();
            s.clientIntent = StoreClient.ClientIntent.SELL;
            s.isBargainAvailable = false;
            // A named seller, like the game's Retired Gunsmith: not a target (his face can pass for a disguised Aug's).
            s.nonShootable = true;
            s.buyPriceModifier = SELLER_DISCOUNT;
            s.mainDialogue.SetText(s.displayName, Gsx.L(returning ? "fries_seller_again" : "fries_seller_1"))
                .NextDialogue().SetText(s.displayName, Gsx.L("fries_seller_2"))
                .NextDialogue().SetText(s.displayName, Gsx.L("fries_seller_3"))
                .SetEndAction(delegate
                {
                    GameItem gun = Guns.Make(ID, ItemFeatureList.EquipmentCondition.Good);
                    PlayerStore.Instance.AddDirectSellingItemToTable(gun, isOwend: false, isStolen: true);
                });
            s.allDoneDialogue = new Dialogue().SetText(s.displayName, Gsx.L("fries_seller_done")).SetEndAction(delegate
            {
                DialogUIManager.Instance.CurrentClientLeave();
            });
            // Runs before the game starts mainDialogue (StoreUIManager.OnNextClientArrived).
            s.OnArrival = delegate
            {
                if (Gsx.Cash >= SellerPrice()) return;
                onBroke?.Invoke();
                s.mainDialogue = new Dialogue().SetText(s.displayName, Gsx.L("fries_seller_broke")).SetEndAction(delegate
                {
                    DialogUIManager.Instance.CurrentClientLeave();
                });
                Gsx.Log.Log("Marco walks in, sees the player cannot pay and leaves.");
            };
            s.CompleteClientCreation();
            return s;
        }
    }

    /// <summary>Marco's portrait, rebuilt at run time from Recipes/marco.txt and the player's vanilla portraits (no game
    /// sprites shipped). SpriteDict has no add API but exposes a public dictionary, so it is inserted under its key, as
    /// Vex's is. "male" in the key sets his gender (LocGenderHelper.GetGenderFromSpriteName).</summary>
    internal static class MarcoPortrait
    {
        public const string KEY = "gsx_marco_male";

        private sealed class Source
        {
            public string name;
            public int w, h, dx, dy;
            public uint hash;
            public Color32[] pixels;     // top row first; null until read
        }

        private static readonly Dictionary<char, Source> sources = new Dictionary<char, Source>();
        private static readonly Dictionary<int, Dictionary<uint, uint>> tables = new Dictionary<int, Dictionary<uint, uint>>();
        private static readonly Dictionary<int, uint> own = new Dictionary<int, uint>();
        private static readonly List<string[]> rows = new List<string[]>();
        private static int width, height;
        private static bool loaded, failed;
        private static Sprite sprite;

        public static void Register()
        {
            ModHook.OnGameLoadedLate += OnLoaded;
            ModHook.OnNewGameStarted += OnNewGame;
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedLate -= OnLoaded;
            ModHook.OnNewGameStarted -= OnNewGame;
            SpriteDict dict = SpriteDict.Instance;   // Unity's == null: a destroyed scene object counts as gone
            if (dict != null && dict.spriteDictionary != null) dict.spriteDictionary.Remove(KEY);
        }

        private static void OnLoaded() => Prepare();
        private static void OnNewGame(string scenarioId) => Prepare();

        /// <summary>Puts the portrait in the game's dictionary; false if it cannot be built yet (Marco then gets a vanilla one).</summary>
        public static bool Prepare()
        {
            SpriteDict dict = SpriteDict.Instance;
            if (dict == null || dict.spriteDictionary == null) return false;
            if (dict.spriteDictionary.TryGetValue(KEY, out Sprite there) && there != null) return true;
            if (sprite == null) sprite = Build();   // Unity's == null: rebuilt if the texture was unloaded
            if (sprite == null) return false;
            dict.spriteDictionary[KEY] = sprite;
            return true;
        }

        private static Sprite Build()
        {
            if (failed || !Load()) return null;
            try
            {
                foreach (Source src in sources.Values)
                {
                    if (src.pixels != null) continue;
                    // the game has two portraits named maleBM_2: the hash picks ours
                    src.pixels = PixelUtil.ReadLoaded(src.name, src.w, src.h, src.hash, out bool found, out bool exact);
                    if (!found) return null;   // portraits not loaded yet: later
                    if (src.pixels == null) return null;
                    if (!exact)
                    {
                        // pieces of another face would not fit: a scavenger portrait instead (CreateSeller)
                        failed = true;
                        src.pixels = null;
                        Gsx.Log.Warning("Game portrait " + src.name + " has changed since Marco's portrait was made; Marco uses a scavenger portrait.");
                        return null;
                    }
                }
                var px = new Color32[width * height];
                for (int y = 0; y < rows.Count && y < height; y++)
                {
                    int x = 0;
                    foreach (string t in rows[y])
                    {
                        if (t[0] == '.')
                        {
                            x += int.Parse(t.Substring(1));
                        }
                        else if (t[0] == 'o')
                        {
                            px[y * width + x] = PixelUtil.Unpack(own[int.Parse(t.Substring(1))]);
                            x++;
                        }
                        else
                        {
                            Source src = sources[t[0]];
                            int star = t.IndexOf('*');
                            int table = int.Parse(t.Substring(1, star - 1));
                            int n = int.Parse(t.Substring(star + 1));
                            for (int i = 0; i < n; i++, x++)
                            {
                                Color32 c = PixelUtil.Norm(src.pixels[(y + src.dy) * src.w + x + src.dx]);
                                if (table != 0 && tables.TryGetValue(table, out var map) && map.TryGetValue(PixelUtil.Pack(c), out uint to))
                                {
                                    c = PixelUtil.Unpack(to);
                                }
                                px[y * width + x] = c;
                            }
                        }
                    }
                }
                Gsx.Log.Log("Marco's portrait rebuilt from the game's portraits.");
                return PixelUtil.MakeSprite(KEY, px, width, height);
            }
            catch (System.Exception e)
            {
                failed = true;
                Gsx.Log.Error("Marco's portrait could not be rebuilt: " + e);
                return null;
            }
        }

        private static bool Load()
        {
            if (loaded) return true;
            if (failed) return false;
            try
            {
                string text = ModHelper.ReadModFileText(Gsx.MOD_ID, "Recipes/marco.txt");
                if (text == null) throw new System.Exception("Recipes/marco.txt is missing");
                foreach (string raw in text.Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    string[] k = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                    switch (k[0])
                    {
                        case "source":
                            sources[k[1][0]] = new Source
                            {
                                name = k[2], w = int.Parse(k[3]), h = int.Parse(k[4]),
                                hash = uint.Parse(k[5], System.Globalization.NumberStyles.HexNumber),
                                dx = int.Parse(k[6]), dy = int.Parse(k[7]),
                            };
                            break;
                        case "table":
                            var map = new Dictionary<uint, uint>();
                            for (int i = 2; i < k.Length; i++)
                            {
                                string[] p = k[i].Split('>');
                                map[uint.Parse(p[0], System.Globalization.NumberStyles.HexNumber)] = uint.Parse(p[1], System.Globalization.NumberStyles.HexNumber);
                            }
                            tables[int.Parse(k[1])] = map;
                            break;
                        case "own":
                            own[int.Parse(k[1])] = uint.Parse(k[2], System.Globalization.NumberStyles.HexNumber);
                            break;
                        case "portrait":
                            width = int.Parse(k[2]); height = int.Parse(k[3]);
                            break;
                        case "row":
                            var toks = new string[k.Length - 1];
                            System.Array.Copy(k, 1, toks, 0, toks.Length);
                            rows.Add(toks);
                            break;
                    }
                }
                loaded = true;
                return true;
            }
            catch (System.Exception e)
            {
                failed = true;
                Gsx.Log.Error("Recipes/marco.txt could not be read: " + e);
                return false;
            }
        }
    }

    /// <summary>The gun's bubble: a copy of the game's tooltip window kept above the gun on the overlay root, plus the clock
    /// for idle lines and the Security. One object for the whole game.</summary>
    internal class FriesVoice : MonoBehaviour
    {
        private const int BUBBLE_WIDTH = 34;
        private const float SECONDS_BASE = 2.2f, SECONDS_PER_CHAR = 0.055f;
        private const float IDLE_MIN = 90f, IDLE_MAX = 180f;
        /// <summary>First idle line after a load or wake-up, counted from the morning report closing.</summary>
        private const float WAKE_MIN = 45f, WAKE_MAX = 90f;
        private static bool rested = true;
        /// <summary>The bubble steps aside when the player is busy with another item, once a line has been up this long.</summary>
        private const float HUSH_AFTER = 1.5f, TOOLTIP_FRESH = 0.25f;
        private static readonly Vector2 OFFSET = new Vector2(18f, 26f);
        /// <summary>Talking frames (Textures/Items/gsx_fries_*.png) shown through GameItemElement.ApplyAnimationFrame,
        /// like SpriteAnimationHelper but without its saved tags.</summary>
        private static readonly string[] TALK = { "talk_a", "talk_b", "talk_a", "idle", "talk_b", "talk_a", "look_l", "talk_b", "talk_a", "idle", "look_r" };
        private const float FRAME_SECONDS = 0.12f, BLINK_SECONDS = 0.14f, BLINK_MIN = 2.8f, BLINK_MAX = 5.6f;

        private static FriesVoice instance;
        private readonly Dictionary<string, Sprite> frames = new Dictionary<string, Sprite>();
        private GameItemElement animated;
        private int talkStep;
        private float nextFrame, blinkAt, blinkEnd;
        private PixelWindow window;
        private RichTextElement text;
        private GameItemElement speaker;
        /// <summary>Where the bubble sits when not on the gun (the trash can it is shut in).</summary>
        private GameItemElement anchor;
        private readonly Queue<string> pending = new Queue<string>();
        private float hideAt, nextIdle, lineAt, otherTooltipAt = -1f;
        private bool canHush = true;
        /// <summary>Seconds left on its first words when a screen opened over them: shown again once it closes.</summary>
        private float held;
        private Vector2 shownAt;
        private StoreClientInstance lastClient;

        public static bool Talking => instance != null && instance.HasWindow() && instance.window.IsVisible();

        /// <summary>The overlay root dies with the scene but this object does not; a destroyed window is dropped so IsVisible
        /// never throws in the drag code.</summary>
        private bool HasWindow()
        {
            if (window != null && window.handler == null)
            {
                window = null;
                text = null;
            }
            return window != null;
        }

        private static readonly HashSet<string> reported = new HashSet<string>();

        /// <summary>Runs a reaction from a game patch: errors are logged once, never thrown into the game's drag code.</summary>
        public static void Safe(string where, System.Action action)
        {
            try { action(); }
            catch (System.Exception e)
            {
                if (reported.Add(where)) Gsx.Log.Error("FR1-ES " + where + " failed (shown once): " + e);
            }
        }

        public static void Ensure()
        {
            if (instance != null) return;
            GameObject go = new GameObject("GsxFriesVoice");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<FriesVoice>();
        }

        /// <summary>A save loaded (OnGameLoadedLate) or the morning report opened (OnWakingUpLate).</summary>
        public static void Rest() => rested = true;

        public static void Shutdown()
        {
            if (instance == null) return;
            if (instance.HasWindow()) instance.window.Hide();
            instance.RestoreFace();
            Destroy(instance.gameObject);
            instance = null;
        }

        /// <param name="canHush">false for its first words (a story told once): never hidden for another item.</param>
        public static void Say(GameItemElement gun, string line, bool interrupt, GameItemElement anchor = null, bool canHush = true)
        {
            Ensure();
            if (string.IsNullOrEmpty(line)) return;
            if (instance.speaker != null && instance.speaker != gun) interrupt = true;
            if (interrupt) instance.pending.Clear();
            if (interrupt || !Talking) instance.canHush = canHush;
            else instance.canHush &= canHush;
            instance.speaker = gun;
            instance.anchor = anchor;
            line = FriesTrouble.Muffle(gun, line);
            foreach (string part in line.Split('|'))
            {
                if (part.Trim().Length > 0) instance.pending.Enqueue(part.Trim());
            }
            if (interrupt || !Talking) instance.Next();
            instance.nextIdle = Time.realtimeSinceStartup + Random.Range(IDLE_MIN, IDLE_MAX);
        }

        /// <summary>The game rebuilds a tooltip every frame (OnCreateTooltipLate): one for another item
        /// means the player is looking at it.</summary>
        public static void OnTooltip(GameItem item)
        {
            if (instance != null && item != null && item != instance.speaker) instance.otherTooltipAt = Time.realtimeSinceStartup;
        }

        private bool PlayerBusyElsewhere(float now)
        {
            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            if (drag != null && drag.IsDraggingItem && drag.GetCurrentItem() != speaker) return true;
            return now - otherTooltipAt < TOOLTIP_FRESH;
        }

        private void Next()
        {
            if (pending.Count == 0 || speaker == null)
            {
                if (HasWindow()) window.Hide();
                return;
            }
            held = 0f;
            string line = pending.Dequeue();
            if (!HasWindow())
            {
                if (RenderHandler.current == null) return;
                window = new PixelWindow();
                window.handler.SetParent(RenderHandler.current.overlayRoot);
                window.handler.rectTransform.SetAsFirstSibling();   // under the game's own overlay windows (confirm, tooltip, dragged item)
                window.handler.name = "FR1-ES Bubble";
                text = new RichTextElement(canResize: false, -1, -1, hasRaycast: false);
                text.SetPadding(8, 8, 8, 8);
                window.Attach(text);
            }
            RichTextBuilder b = new RichTextBuilder(BUBBLE_WIDTH);
            b.AddLine(Gsx.L("fries_bubble_name"), color: RenderHandler.ColorPalette.LightCyan, bold: true);   // the cyan of the item tooltip's type tags (CommonTooltipHelper)
            b.Add(line);
            text.SetRichText(b.Build(), BUBBLE_WIDTH);
            window.Validate();
            Place(force: true);
            if (DialogUIManager.Instance != null && PlayerStore.HasInstance && PlayerStore.Instance.dialogHistory != null)
                DialogUIManager.Instance.UpdateDialogHistory("<b>" + Gsx.L("fries_bubble_name") + ":</b> " + line);
            lineAt = Time.realtimeSinceStartup;
            hideAt = lineAt + SECONDS_BASE + SECONDS_PER_CHAR * line.Length;
        }

        /// <summary>Mouth and eyes while a bubble is up; a blink now and then otherwise.</summary>
        private void Animate(GameItemElement gun, float now)
        {
            if (Talking && speaker != null)
            {
                if (now < nextFrame) return;
                nextFrame = now + FRAME_SECONDS;
                ShowFace(speaker, TALK[talkStep++ % TALK.Length]);
                return;
            }
            if (animated != null && now >= blinkEnd) RestoreFace();
            if (gun != null && now >= blinkAt)
            {
                blinkAt = now + Random.Range(BLINK_MIN, BLINK_MAX);
                blinkEnd = now + BLINK_SECONDS;
                ShowFace(gun, "blink");
            }
        }

        private void ShowFace(GameItemElement gun, string face)
        {
            if (animated != null && animated != gun) RestoreFace();
            if (gun == null || gun.IsDestroyed()) return;
            if (gun.identifier != Fries.ID) return;   // her chip in another weapon: a voice, no face
            Sprite frame = Frame(face);
            if (frame == null)
            {
                if (animated == gun) RestoreFace();
                return;
            }
            gun.ApplyAnimationFrame(frame);
            animated = gun;
        }

        /// <summary>Back to the item's own sprite (the game's ValidatePartialSprite reads it again).</summary>
        private void RestoreFace()
        {
            if (animated != null && !animated.IsDestroyed()) animated.ValidatePartialSprite();
            animated = null;
        }

        private Sprite Frame(string face)
        {
            if (face == "idle") return null;
            if (frames.TryGetValue(face, out Sprite cached)) return cached;
            LoadedMod mod = Gsx.Mod;
            if (mod == null || !mod.Sprites.TryGetValue(Fries.ID + "_" + face, out Sprite sprite)) return null;
            frames[face] = sprite;
            return sprite;
        }

        private void Place(bool force)
        {
            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            bool dragged = drag != null && drag.IsDraggingItem && drag.GetCurrentItem() == speaker;
            bool onAnchor = !dragged && anchor != null && !anchor.IsDestroyed() && !Fries.IsShown(speaker);
            Vector2 at = dragged ? speaker.GetFakeRotatorCenteredPosition()
                : onAnchor ? anchor.GetRotatorCenteredPosition() : speaker.GetRotatorCenteredPosition();
            if (!force && (at - shownAt).sqrMagnitude < 1f) return;
            shownAt = at;
            window.Show(at, OFFSET, fixTooltipBounds: true);
        }

        private void Update() => Safe("update", Tick);

        private string wakeWait;

        private void LogWakeWait()
        {
            GameItemElement owned = null;
            foreach (GameItemElement e in Fries.Owned()) { owned = e; break; }
            string why = owned == null ? null
                : Fries.ScreenOpen() ? "a game screen is open"
                : !Fries.IsShown(owned) ? "it is not on screen (shut in a container?)"
                : PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()?.identifier == Fries.SELLER_ID ? "Marco is still at the counter"
                : null;
            if (why == wakeWait) return;
            wakeWait = why;
            if (why != null) Gsx.Log.Log("FR1-ES first words wait: " + why + ".");
        }

        private void Tick()
        {
            // Not PlayerStore.Instance == null: that getter makes a new store. On quitting, the game drops the store a frame
            // before the scene: the old gun, still drawn, would wake up in the next new game's store.
            if (!PlayerStore.HasInstance || EmporiumEntry.Instance == null)
            {
                if (Talking) window.Hide();
                pending.Clear();
                animated = null;
                held = 0f;
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (!Talking && held <= 0f && pending.Count == 0 && !Fries.AnyOwned()) return;

            if (!Fries.Awake) LogWakeWait();
            if (Fries.ScreenOpen())
            {
                // a game screen over the store: no bubble on top of it; its first words wait, the rest is dropped
                if (Talking)
                {
                    window.Hide();
                    if (canHush) pending.Clear();
                    else held = Mathf.Max(hideAt - now, SECONDS_BASE);
                }
                return;
            }
            if (held > 0f && HasWindow() && speaker != null && speaker.parentInventory != null)
            {
                lineAt = now;
                hideAt = now + held;
                held = 0f;
                Place(force: true);
            }
            if (rested)
            {
                rested = false;
                nextIdle = now + Random.Range(WAKE_MIN, WAKE_MAX);
            }

            if (Talking)
            {
                bool lost = speaker == null || speaker.parentInventory == null;
                if (lost || (canHush && now - lineAt >= HUSH_AFTER && PlayerBusyElsewhere(now))) { pending.Clear(); window.Hide(); }
                else if (now >= hideAt) Next();
                else Place(force: false);
            }

            GameItemElement gun = Fries.Visible();
            if (Fries.Awake) Animate(gun, now);
            StoreClientInstance client = PlayerStore.Instance.currentClientInstance;
            if (gun != null && !Fries.Awake)
            {
                // first words once it is the player's and Marco is gone
                if (client == null || client.GetClientBlueprint()?.identifier != Fries.SELLER_ID) Fries.WakeUp(gun);
                lastClient = client;
                return;
            }
            if (client != lastClient)
            {
                lastClient = client;
                if (gun != null && client?.GetClientBlueprint()?.clientIntent == StoreClient.ClientIntent.INSPECTION)
                {
                    Fries.Say(gun, "security", true);
                    return;
                }
            }
            GameItemElement talker = gun ?? (Fries.Awake ? Fries.Binned() : null);   // in a closed trash can: still heard
            if (talker != null && !Talking && now >= nextIdle)
            {
                nextIdle = now + Random.Range(IDLE_MIN, IDLE_MAX);
                ItemMouseDragHandler drag = ItemMouseDragHandler.current;
                if ((drag == null || !drag.IsDraggingItem) && now - otherTooltipAt >= TOOLTIP_FRESH)
                {
                    if (Fries.InTrash(talker)) Fries.Say(talker, "binned", false);
                    else Fries.Say(talker, "idle", false, Fries.InsultsToday);
                }
            }
        }
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "StartDrag", new System.Type[0])]
    internal static class FriesPickUpPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(FriesPickUpPatch));

        private static void Postfix(ItemMouseDragHandler __instance)
        {
            if (__instance.IsDraggingItem) FriesVoice.Safe("pick-up", () => Fries.OnPickedUp(__instance.GetCurrentItem()));
        }

        // before the drag takes a part off its gun
        private static void Prefix() => FriesVoice.Safe("suppressor", FriesTrouble.NoteSuppressors);
    }

    /// <summary>EndDrag has a cancelled flag in some builds: patch whichever overload exists.
    /// Without the flag a cancel counts as a drop.</summary>
    [HarmonyPatch]
    internal static class FriesDropPatch
    {
        private static System.Reflection.MethodBase TargetMethod() =>
            HarmonyLib.AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag", new[] { typeof(bool) })
            ?? HarmonyLib.AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag", new System.Type[0]);

        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(FriesDropPatch));

        private static void Prefix(ItemMouseDragHandler __instance, out GameItem __state)
        {
            __state = __instance.GetCurrentItem();
            FriesVoice.Safe("drop", Fries.BeginDrop);
        }

        private static void Postfix(GameItem __state, object[] __args)
        {
            bool cancelled = __args.Length > 0 && __args[0] is bool b && b;   // a cancelled drag puts it back where it was
            if (!cancelled) FriesVoice.Safe("drop", () => Fries.OnDropped(__state));
            FriesVoice.Safe("suppressor", FriesTrouble.CheckSuppressors);
        }
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.OnAddedToClientArea), new System.Type[0])]
    internal static class FriesCounterPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(FriesCounterPatch));

        private static void Postfix(GameItem __instance) => FriesVoice.Safe("counter", () => Fries.OnCounter(__instance));
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.OnAddedToShowcaseArea), new System.Type[0])]
    internal static class FriesShowcasePatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(FriesShowcasePatch));

        private static void Postfix(GameItem __instance) => FriesVoice.Safe("showcase", () => Fries.OnShowcase(__instance));
    }

    [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnItemSold), new[] { typeof(GameItem), typeof(int), typeof(int), typeof(StoreClient) })]
    internal static class FriesSoldPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(FriesSoldPatch));

        private static void Postfix(GameItem item) => FriesVoice.Safe("sold", () => Fries.OnSold(item));
    }
}

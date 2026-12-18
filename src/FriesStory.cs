using System.Collections.Generic;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>More around FR1-ES (Fries.cs), through hooks and a polling object only (no patch):
    /// - Reactions: Vex contracts, gun permits, a delivered order, Security closing in, an inspection it survived.
    /// - Display case: it calls out disguised Augs and wanted customers, loudly: its stolen Heat goes back to 100.
    /// - Story: Marco tells where it comes from, then the maker's claimant claims it (hand over, keep or lie).
    /// Every step waits while the player has no FR1-ES; nothing starts before it has woken up.</summary>
    internal static class FriesStory
    {
        public const string MARCO_ID = Gsx.MOD_ID + ".fries_marco_story";
        public const string CLAIMANT_ID = Gsx.MOD_ID + ".fries_claimant";

        // Game data (SetModData): stage 0 none, 1 Marco told, 2 claimant announced, 3 over.
        private const string KEY_STAGE = "fries_story_stage";
        private const string KEY_ENDING = "fries_story_ending";       // 1 handed over, 2 kept, 3 lied, 4 caught lying
        private const string KEY_SEEN_DAY = "fries_story_seen_day";   // first day it was awake and the player's
        private const string KEY_MARCO_DAY = "fries_story_marco_day"; // Marco's last visit (told or not)
        private const string KEY_CLAIM_DAY = "fries_story_claim_day"; // first day the claimant may come
        private const string KEY_CLAIM_FACE = "fries_claim_face";     // the claimant's portrait, the same on every visit
        private const string KEY_CLAIM_VISITS = "fries_claim_visits"; // claimant visits so far: the second one can't be sent away
        // After the story (-1 none, else the first day of the visit).
        private const string KEY_ANGRY_DAY = "fries_marco_angry_day"; // handed over: Marco comes back furious
        private const string KEY_MARCO_GONE = "fries_marco_gone";     // 1: Marco never comes back (no more sales)
        private const string KEY_TEAM_DAY = "fries_team_day";         // kept or caught: the corpo recovery team
        private const string KEY_CHECK_DAY = "fries_check_day";       // lied: the claimant back with a scanner
        public const string TEAM_ID = Gsx.MOD_ID + ".fries_team";
        public const string CHECK_ID = Gsx.MOD_ID + ".fries_check";
        public const string MARCO_ANGRY_ID = Gsx.MOD_ID + ".fries_marco_angry";
        public const string CHIP_ID = "gsx_corpo_data";

        public const int STAGE_NONE = 0, STAGE_TOLD = 1, STAGE_ANNOUNCED = 2, STAGE_OVER = 3;
        public const int END_GIVEN = 1, END_KEPT = 2, END_LIED = 3, END_CAUGHT = 4;

        private const int MARCO_AFTER_DAYS = 3, MARCO_CHANCE = 30;
        /// <summary>No visit to Vex: the claimant comes on his own this many days after Marco (chance per day).</summary>
        private const int CLAIM_AFTER_DAYS = 5, CLAIM_CHANCE = 30;
        /// <summary>A visit that did not happen (no FR1-ES, sent away) comes back this many days later.</summary>
        private const int RETRY_DAYS = 5;
        /// <summary>The maker's bounty: about what Marco charged. Below a counter sale, but clean.</summary>
        public const int RECALL_BOUNTY = 140;
        /// <summary>Kept or lied badly: the claimant reports a stolen prototype (fencing, the gun's value).</summary>
        public const int RECALL_CRIME = 280;
        /// <summary>Heat after shouting at a customer from the display case (the game's own value when Security
        /// recognises a stolen item).</summary>
        public const int TELL_HEAT = 100;

        /// <summary>Story choices weigh like the game's own (a cartel snitch -20, Wanted 3 +15).</summary>
        public const int GIVE_REP = 10, MARCO_REP = -15, LIE_REP = -10;
        private const string UPPER = "FACTION_UPPER_LEVEL", LOWER = "FACTION_LOWER_LEVEL";
        private const int ANGRY_MIN_DAYS = 2, ANGRY_MAX_DAYS = 4, TEAM_MIN_DAYS = 3, TEAM_MAX_DAYS = 6,
            CHECK_MIN_DAYS = 3, CHECK_MAX_DAYS = 5;
        /// <summary>What the team asks to close the file: about the gun's own value (280).</summary>
        public const int TEAM_PRICE = 300;
        /// <summary>The data chip: the game's DNA disk value; contraband 3, so the fence pays about 1.5x (210),
        /// inside his 250-300 budget.</summary>
        public const long CHIP_VALUE = 140;
        public const int CHIP_CONTRABAND = 3;

        private const int ORDER_CHANCE = 50;
        private const int REACTIONS_PER_DAY = 4;
        /// <summary>Security closing in: evidence at which crimes stop fading (SecData.OnNewDay); said once per few days.</summary>
        private const int HEAT_EVIDENCE = 80, HEAT_EVERY_DAYS = 3;

        private static readonly Dictionary<string, int> LINES = new Dictionary<string, int>
        {
            { "aug", 3 }, { "wanted", 3 }, { "order", 4 }, { "heat", 3 }, { "spared", 3 }, { "marco", 2 },
        };
        private static readonly string[] PERMITS = { "GUN_PERMIT_I", "GUN_PERMIT_II", "GUN_PERMIT_III" };
        private static readonly Dictionary<string, int> lastPick = new Dictionary<string, int>();

        public static void Register()
        {
            ModHook.OnGenerateCustomerNormal += AddVisits;
            ModHook.OnNetworkUpgradeUnlocked += OnUnlocked;
            ModHook.OnWakingUpLate += OnMorning;
            ModHook.OnCreateTooltipLate += AddDisplayLine;
            ModHook.OnGameLoadedLate += Reset;
            ModHook.OnShutterOpenedLate += FriesSoul.HoldAll;   // after the morning's new permits
            ModHook.OnNewGameStarted += ResetNewGame;
            FriesTrouble.Register();
            FriesStoryWatch.Ensure();
        }

        public static void Unregister()
        {
            ModHook.OnGenerateCustomerNormal -= AddVisits;
            ModHook.OnNetworkUpgradeUnlocked -= OnUnlocked;
            ModHook.OnWakingUpLate -= OnMorning;
            ModHook.OnCreateTooltipLate -= AddDisplayLine;
            ModHook.OnGameLoadedLate -= Reset;
            ModHook.OnShutterOpenedLate -= FriesSoul.HoldAll;
            ModHook.OnNewGameStarted -= ResetNewGame;
            FriesTrouble.Unregister();
            FriesStoryWatch.Shutdown();
        }

        private static void ResetNewGame(string _) => Reset();
        private static void Reset()
        {
            FriesStoryWatch.ResetGame();
            FriesSoul.TrackAll();
        }

        private static int Get(string key, int fallback) => ModHelper.GetModDataInt(Gsx.MOD_ID, key, fallback);
        private static void Set(string key, int value) => ModHelper.SetModDataInt(Gsx.MOD_ID, key, value);
        public static int Stage => Get(KEY_STAGE, STAGE_NONE);
        public static int Ending => Get(KEY_ENDING, 0);
        private static int Today => StoreStation.GetDayCounter();

        /// <summary>A random line of a kind, never the same twice in a row.</summary>
        public static string Line(string kind, params object[] args)
        {
            int count = LINES.TryGetValue(kind, out int n) ? n : 1;
            int last = lastPick.TryGetValue(kind, out int l) ? l : 0;
            int pick = RNG.GetRandomInt(1, count);
            if (count > 1 && pick == last) pick = pick % count + 1;
            lastPick[kind] = pick;
            return Gsx.L("fries_" + kind + "_" + pick, args);
        }

        /// <summary>Every FR1-ES the store holds (containers, hiding spot and floor included), owned or not.</summary>
        public static List<GameItem> AllFries()
        {
            var found = new List<GameItem>();
            if (EmporiumEntry.Instance == null) return found;
            foreach (GameItem i in EmporiumEntry.Instance.GetAllItems())
            {
                if (Fries.Is(i) && !(i is GameItemElement e && e.IsDestroyed())) found.Add(i);
            }
            return found;
        }

        public static bool PlayerHasFries() => AllFries().Exists(GeneralHelper.IsItemOwned);

        /// <summary>Inside a hiding spot (smuggler bay, hidden container): the game's inspection skips it
        /// (ContrabandHelper.RecursiveInspect), so do the corpo's scanners.</summary>
        public static bool Hidden(GameItem gun) =>
            GraphUtils.FindParentType<GameItem>(gun, ContrabandHelper.IsBlockSearchContainer, _ => true) != null;

        /// <summary>The player's FR1-ES a scanner would find: same places as the game's inspection
        /// (ContrabandHelper.StartInspection; behind the poster only once it is pulled), hiding spots skipped.</summary>
        public static List<GameItem> Exposed()
        {
            var found = new List<GameItem>();
            EmporiumEntry e = EmporiumEntry.Instance;
            if (e == null) return found;
            var roots = new List<GraphNodeStorage> { e.invElement, e.frontInvinvElement, e.backInvinvElement, e.showcaseElement, e.trashInvElement };
            if (StorePoster.Instance != null && StorePoster.Instance.isPulled) roots.Add(e.hiddenElement);
            foreach (GraphNodeStorage root in roots)
            {
                if (root == null) continue;
                foreach (GameItem i in GraphUtils.FindAllChildrenType<GameItem>(root))
                {
                    if (Fries.Is(i) && !(i is GameItemElement el && el.IsDestroyed()) && GeneralHelper.IsItemOwned(i) && !Hidden(i)) found.Add(i);
                }
            }
            return found;
        }

        /// <summary>Marco sells no more FR1-ES: furious visit pending, or gone for good.</summary>
        public static bool MarcoAway => Get(KEY_MARCO_GONE, 0) == 1 || Get(KEY_ANGRY_DAY, -1) >= 0;

        /// <summary>An awake FR1-ES of the player's on screen (none while a game screen is open).</summary>
        public static GameItemElement Speaker() => Fries.Awake ? Fries.Visible() : null;

        /// <summary>Says a line now if it is on screen; nothing otherwise.</summary>
        public static void SayNow(string line)
        {
            GameItemElement gun = Speaker();
            if (gun != null) FriesVoice.Say(gun, line, true);
        }

        /// <summary>An awake FR1-ES of the player's sitting in the display case, on screen.</summary>
        public static GameItemElement InDisplayCase()
        {
            GameGridInventory showcase = EmporiumEntry.Instance?.showcaseElement;
            if (!Fries.Awake || showcase == null || Fries.ScreenOpen()) return null;
            foreach (GameItemElement e in Fries.Owned())
            {
                if (e.parentInventory == showcase && Fries.IsShown(e)) return e;
            }
            return null;
        }

        // ---- reactions ------------------------------------------------------------------------

        private static void OnUnlocked(string id)
        {
            if (!Fries.Awake || !PlayerHasFries() || id == null) return;
            for (int n = 1; n <= 3; n++)
            {
                if (id == Progression.ContractId(n)) FriesStoryWatch.React(Gsx.L("fries_contract_" + n));
                else if (id == PERMITS[n - 1]) FriesStoryWatch.React(Gsx.L("fries_permit_" + n));
            }
        }

        /// <summary>From OrderDeliveredPatch: a gun order filled while it watches.</summary>
        public static void OnOrderDelivered()
        {
            if (Speaker() != null && RNG.Roll(ORDER_CHANCE)) FriesStoryWatch.React(Line("order"));
        }

        private static void OnMorning() => FriesStoryWatch.CheckHeatToday();

        /// <summary>Security closing in on the store (evidence high and crimes no longer fading).</summary>
        public static bool SecurityClosingIn()
        {
            SecData sec = PlayerStore.Instance?.secData;
            return sec != null && sec.evidenceLevel >= HEAT_EVIDENCE && sec.GetTotalCrimeValue() >= 100;
        }

        public static int HeatEveryDays => HEAT_EVERY_DAYS;
        public static int ReactionsPerDay => REACTIONS_PER_DAY;

        /// <summary>A customer at the counter who is a disguised Aug or a wanted criminal the player has not dealt with.</summary>
        public static bool IsShady(StoreClient c) =>
            c != null && !c.isSecurity && ((c.isAug && !c.isAugScanned) || (c.isWanted && !c.reported));

        /// <summary>The display case call-out: a shout every witness remembers, so its Heat goes back up.</summary>
        public static void CallOut(GameItemElement gun, StoreClient client)
        {
            FriesVoice.Say(gun, Line(client.isAug ? "aug" : "wanted"), true);
            StolenHelper.SetHeat(gun, TELL_HEAT);
            Gsx.Log.Log("FR1-ES called out a customer from the display case (" + (client.isAug ? "Aug" : "wanted") + "); its Heat is back to " + TELL_HEAT + "%.");
        }

        /// <summary>Tooltip: what the display case does, under its own lines.</summary>
        private static void AddDisplayLine(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || !Fries.Is(item) || !Fries.Awake || !GeneralHelper.IsItemOwned(item)) return;
            builder.AddLine(Gsx.L("gsx_fries_display_line", TELL_HEAT), color: RenderHandler.ColorPalette.LightRed);
        }

        // ---- the story ------------------------------------------------------------------------

        /// <summary>First day it is awake and the player's: the story counts from there.</summary>
        public static void NoteSeen()
        {
            // runs every frame: tracked guns only, not a walk through the whole store
            if (Get(KEY_SEEN_DAY, -1) >= 0 || !Fries.Awake) return;
            bool owned = false;
            foreach (GameItemElement _ in Fries.Owned()) { owned = true; break; }
            if (!owned) return;
            Set(KEY_SEEN_DAY, Today);
            Gsx.Log.Log("FR1-ES story: counting from day " + Today + ".");
        }

        private static void AddVisits(StoreClientManager manager)
        {
            try
            {
                if (manager == null || PlayerStore.Instance == null) return;
                AddAftermath(manager);
                if (!Fries.Awake) return;
                int stage = Stage, day = Today, seen = Get(KEY_SEEN_DAY, -1);
                if (stage >= STAGE_OVER || seen < 0 || !PlayerHasFries()) return;
                if (stage == STAGE_NONE)
                {
                    int last = Get(KEY_MARCO_DAY, -1);
                    if (day < seen + MARCO_AFTER_DAYS || (last >= 0 && day < last + RETRY_DAYS) || !RNG.Roll(MARCO_CHANCE)) return;
                    manager.AddClient(CreateMarco());
                    Gsx.Log.Log("FR1-ES story: Marco comes to talk today.");
                }
                else if (stage == STAGE_TOLD)
                {
                    if (day < Get(KEY_MARCO_DAY, day) + CLAIM_AFTER_DAYS || !RNG.Roll(CLAIM_CHANCE)) return;
                    manager.AddClient(CreateClaimant());
                    Gsx.Log.Log("FR1-ES story: the claimant comes today (no warning from Vex).");
                }
                else if (day >= Get(KEY_CLAIM_DAY, day))
                {
                    manager.AddClient(CreateClaimant());
                    Gsx.Log.Log("FR1-ES story: the claimant comes today.");
                }
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("FR1-ES story visit: " + e);
            }
        }

        /// <summary>What follows the story's choice: Marco furious, the claimant back with a scanner, the recovery team.
        /// Each comes once (the key is cleared when he walks in); not served before closing: back the next day.</summary>
        private static void AddAftermath(StoreClientManager manager)
        {
            int day = Today, angry = Get(KEY_ANGRY_DAY, -1), check = Get(KEY_CHECK_DAY, -1), team = Get(KEY_TEAM_DAY, -1);
            if (angry >= 0 && day >= angry)
            {
                manager.AddClient(CreateAngryMarco());
                Gsx.Log.Log("FR1-ES story: Marco comes back furious today.");
            }
            if (check >= 0 && day >= check)
            {
                manager.AddClient(CreateCheck());
                Gsx.Log.Log("FR1-ES story: the claimant comes back with a scanner today.");
            }
            else if (team >= 0 && day >= team)
            {
                manager.AddClient(CreateTeam());
                FriesStoryWatch.React(Gsx.L("fries_team_today"), story: true);
                Gsx.Log.Log("FR1-ES story: the corpo recovery team comes today.");
            }
        }

        /// <summary>From NightShop.StatusLines: Vex warns the player the night before the claimant comes.</summary>
        public static void VexLine(List<string> lines)
        {
            try
            {
                if (lines == null || Stage != STAGE_TOLD || !Fries.Awake || !PlayerHasFries()) return;
                lines.Add(Gsx.L("shop_vex_fries_claim"));
                Set(KEY_STAGE, STAGE_ANNOUNCED);
                Set(KEY_CLAIM_DAY, Today + 1);
                Gsx.Log.Log("FR1-ES story: Vex warned about the claimant; he comes from day " + (Today + 1) + ".");
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("FR1-ES story, Vex's line: " + e);
            }
        }

        private static void Leave() => DialogUIManager.Instance?.CurrentClientLeave();

        /// <summary>Marco comes back to talk: where FR1-ES really comes from. Says so and leaves if it is gone.</summary>
        private static StoreClient NewMarco(string id)
        {
            StoreClient s = new StoreClient();
            s.identifier = id;
            s.displayName = Gsx.L("fries_seller_name");
            s.clientFaction = LOWER;
            StoreClientFactionSetup.InitScav(s);
            s.spriteName = MarcoPortrait.Prepare() ? MarcoPortrait.KEY : SpriteDict.GetRandomScavMaleSpriteName();
            s.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            s.isBargainAvailable = false;
            s.nonShootable = true;  // a named character, like the game's named sellers
            return s;
        }

        public static StoreClient CreateMarco()
        {
            StoreClient s = NewMarco(MARCO_ID);
            s.dismissable = true;   // sent away: he tries again another day
            string name = s.displayName;
            s.mainDialogue.SetText(name, Gsx.L("fries_story_marco_1"))
                .SetEndAction(() => SayNow(Line("marco")))
                .NextDialogue().SetText(name, Gsx.L("fries_story_marco_2"))
                .NextDialogue().SetText(name, Gsx.L("fries_story_marco_3"))
                .NextDialogue().SetText(name, Gsx.L("fries_story_marco_4"))
                .SetEndAction(delegate
                {
                    if (Stage == STAGE_NONE)
                    {
                        Set(KEY_STAGE, STAGE_TOLD);
                        Gsx.Log.Log("FR1-ES story: Marco told its origin.");
                    }
                    Leave();
                });
            s.OnArrival = delegate
            {
                Set(KEY_MARCO_DAY, Today);
                if (PlayerHasFries()) return;
                s.mainDialogue = new Dialogue().SetText(name, Gsx.L("fries_story_marco_gone")).SetEndAction(Leave);
            };
            return s;
        }

        /// <summary>The maker's claimant: hand it over (bounty, final), keep it (reported, Heat 100) or lie
        /// (works only if no FR1-ES is on screen to answer).</summary>
        public static StoreClient CreateClaimant()
        {
            StoreClient a = new StoreClient();
            a.identifier = CLAIMANT_ID;
            a.displayName = Gsx.L("fries_story_claimant_name");
            StoreClientFactionSetup.InitUpperLevelCitizen(a);
            a.spriteName = ClaimantFace();
            a.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            a.isBargainAvailable = false;
            a.dismissable = Get(KEY_CLAIM_VISITS, 0) == 0;   // sent away once: back in a few days, then he wants an answer
            a.nonShootable = true;
            string name = a.displayName;

            Dialogue terms = a.mainDialogue.SetText(name, Gsx.L("fries_story_claimant_1"))
                .NextDialogue().SetText(name, Gsx.L("fries_story_claimant_2"))
                .NextDialogue().SetText(name, Gsx.L("fries_story_claimant_3", RECALL_BOUNTY))
                .NextDialogue().SetText(name, Gsx.L("fries_story_claimant_4"));

            Dialogue give = new Dialogue();
            give.SetText("PLAYER", Gsx.L("fries_story_choice_give", RECALL_BOUNTY)).NextDialogue()
                .SetText(name, Gsx.L("fries_story_claimant_given"))
                .SetEndAction(delegate { HandOver(); Leave(); });
            Dialogue keep = new Dialogue();
            keep.SetText("PLAYER", Gsx.L("fries_story_choice_keep")).NextDialogue()
                .SetText(name, Gsx.L("fries_story_claimant_kept"))
                .SetEndAction(delegate { Keep(END_KEPT); Leave(); });
            Dialogue lieReply = new Dialogue();
            Dialogue lie = new Dialogue();
            lie.SetText("PLAYER", Gsx.L("fries_story_choice_lie")).SetNextDialogue(lieReply);

            terms.AddChoice(DirectoryMaster.Item("$"), "", "", give, () => SayNow(Gsx.L("fries_claim_bye")))
                .AddChoice(DirectoryMaster.Item("$"), "", "", keep, () => SayNow(Gsx.L("fries_claim_kept")))
                .AddChoice(DirectoryMaster.Item("$"), "", "", lie, delegate
                {
                    // Runs before the reply (DialogUIManager.SelectChoice): a gun on screen answers for itself.
                    bool caught = Speaker() != null;
                    if (caught) SayNow(Gsx.L("fries_claim_blurt"));
                    lieReply.SetText(name, Gsx.L(caught ? "fries_story_claimant_caught" : "fries_story_claimant_fooled"))
                        .SetEndAction(delegate
                        {
                            if (caught) Unmasked();
                            else
                            {
                                End(END_LIED);
                                Set(KEY_CHECK_DAY, Today + RNG.GetRandomInt(CHECK_MIN_DAYS, CHECK_MAX_DAYS));
                            }
                            Leave();
                        });
                });

            a.OnArrival = delegate
            {
                if (Stage >= STAGE_OVER)   // story settled (test button): no second claim
                {
                    a.mainDialogue = new Dialogue().SetText(name, Gsx.L("fries_story_claimant_none")).SetEndAction(Leave);
                    return;
                }
                // counted as a visit now: sent away, he is back in RETRY_DAYS
                Set(KEY_STAGE, STAGE_ANNOUNCED);
                Set(KEY_CLAIM_DAY, Today + RETRY_DAYS);
                if (PlayerHasFries())
                {
                    Set(KEY_CLAIM_VISITS, Get(KEY_CLAIM_VISITS, 0) + 1);
                    return;
                }
                a.mainDialogue = new Dialogue().SetText(name, Gsx.L("fries_story_claimant_none")).SetEndAction(Leave);
                Gsx.Log.Log("FR1-ES story: the claimant finds no FR1-ES and leaves; back in " + RETRY_DAYS + " days.");
            };
            return a;
        }

        private static string ClaimantFace()
        {
            string face = ModHelper.GetModData(Gsx.MOD_ID, KEY_CLAIM_FACE, "");
            if (face.Length > 0) return face;
            face = SpriteDict.GetRandomUpperSpriteName();
            ModHelper.SetModData(Gsx.MOD_ID, KEY_CLAIM_FACE, face);
            return face;
        }

        /// <summary>Marco hears it went back to the corpo (they traced it to him): one furious visit, then gone.</summary>
        public static StoreClient CreateAngryMarco()
        {
            StoreClient s = NewMarco(MARCO_ANGRY_ID);
            s.dismissable = false;   // he says it once
            string name = s.displayName;
            s.mainDialogue.SetText(name, Gsx.L("fries_story_marco_angry_1"))
                .NextDialogue().SetText(name, Gsx.L("fries_story_marco_angry_2"))
                .NextDialogue().SetText(name, Gsx.L("fries_story_marco_angry_3"))
                .SetEndAction(Leave);
            s.OnArrival = delegate
            {
                Set(KEY_ANGRY_DAY, -1);
                Set(KEY_MARCO_GONE, 1);
                StoreReputation.ModReputation(LOWER, MARCO_REP);
                Gsx.Log.Log("FR1-ES story: Marco is gone for good (" + MARCO_REP + " lower level).");
            };
            return s;
        }

        /// <summary>The claimant back with a scanner after a lie: an FR1-ES out in the open unmasks it (as if caught
        /// on the spot); all hidden, or none: file closed.</summary>
        public static StoreClient CreateCheck()
        {
            StoreClient a = new StoreClient();
            a.identifier = CHECK_ID;
            a.displayName = Gsx.L("fries_story_claimant_name");
            StoreClientFactionSetup.InitUpperLevelCitizen(a);
            a.spriteName = ClaimantFace();
            a.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            a.isBargainAvailable = false;
            a.dismissable = false;
            a.nonShootable = true;
            string name = a.displayName;
            a.mainDialogue.SetText(name, Gsx.L("fries_story_check_1"))
                .NextDialogue().SetText(name, Gsx.L("fries_story_check_clear"))
                .SetEndAction(delegate { FriesVoice.Safe("check", TeamGone); Leave(); });   // tracking dropped: same ending as the team leaving
            a.OnArrival = delegate
            {
                Set(KEY_CHECK_DAY, -1);
                if (Exposed().Count == 0) return;
                a.mainDialogue = new Dialogue().SetText(name, Gsx.L("fries_story_check_1"))
                    .NextDialogue().SetText(name, Gsx.L("fries_story_check_found"))
                    .SetEndAction(delegate { Unmasked(); Leave(); });
            };
            return a;
        }

        /// <summary>The corpo's recovery team, after it was kept. Every FR1-ES hidden, or none: they leave for good.
        /// Otherwise pay to close the file, or they seize one. Gone without it: FR1-ES spits out a data chip.</summary>
        public static StoreClient CreateTeam()
        {
            StoreClient t = new StoreClient();
            t.identifier = TEAM_ID;
            t.displayName = Gsx.L("fries_story_team_name");
            StoreClientFactionSetup.InitUpperLevelCitizen(t);
            t.spriteName = SpriteDict.GetRandomUpperMaleSpriteName();
            t.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            t.isBargainAvailable = false;
            t.dismissable = false;
            t.nonShootable = true;
            string name = t.displayName;

            Dialogue terms = t.mainDialogue.SetText(name, Gsx.L("fries_story_team_1"))
                .NextDialogue().SetText(name, Gsx.L("fries_story_team_found", TEAM_PRICE));
            Dialogue pay = new Dialogue();
            Dialogue paid = pay.SetText("PLAYER", Gsx.L("fries_story_choice_team_pay", TEAM_PRICE)).NextDialogue();
            bool settled = false;
            paid.SetText(name, Gsx.L("fries_story_team_paid"))
                .SetStartAction(delegate   // settled before the answer, so the answer says how it went
                {
                    if (settled) return;
                    settled = true;
                    FriesVoice.Safe("team", () =>
                    {
                        if (Gsx.Cash >= TEAM_PRICE)
                        {
                            PlayerStore.Instance.ModCash(-TEAM_PRICE);
                            TeamGone();
                        }
                        else
                        {
                            paid.SetText(name, Gsx.L(Seize() ? "fries_story_team_seized" : "fries_story_team_none"));
                        }
                    });
                })
                .SetEndAction(Leave);
            Dialogue refuse = new Dialogue();
            Dialogue taken = refuse.SetText("PLAYER", Gsx.L("fries_story_choice_team_refuse")).NextDialogue();
            bool seized = false;
            taken.SetText(name, Gsx.L("fries_story_team_seized"))
                .SetStartAction(delegate
                {
                    if (seized) return;
                    seized = true;
                    FriesVoice.Safe("team", () =>
                    {
                        if (!Seize()) taken.SetText(name, Gsx.L("fries_story_team_none"));
                    });
                })
                .SetEndAction(Leave);
            terms.AddChoice(DirectoryMaster.Item("$"), "", "", pay, null, () => Gsx.Cash >= TEAM_PRICE)
                .AddChoice(DirectoryMaster.Item("$"), "", "", refuse, null);

            t.OnArrival = delegate
            {
                Set(KEY_TEAM_DAY, -1);   // one visit, whatever happens
                if (Exposed().Count > 0) return;
                t.mainDialogue = new Dialogue().SetText(name, Gsx.L("fries_story_team_1"))
                    .NextDialogue().SetText(name, Gsx.L("fries_story_team_none"))
                    .SetEndAction(delegate { FriesVoice.Safe("team", TeamGone); Leave(); });
            };
            return t;
        }

        /// <summary>Caught lying (on the spot or by the scanner): uptown hears of it, then as if kept.</summary>
        private static void Unmasked()
        {
            StoreReputation.ModReputation(UPPER, LIE_REP);
            Keep(END_CAUGHT);
        }

        /// <summary>The team takes one FR1-ES they can see (the one on screen first). None left in sight
        /// (hidden during the talk): they leave, false.</summary>
        private static bool Seize()
        {
            List<GameItem> seen = Exposed();
            if (seen.Count == 0)
            {
                TeamGone();
                return false;
            }
            GiveUp(seen.Find(Fries.IsShown) ?? seen[0]);
            Gsx.Log.Log("FR1-ES story: the recovery team seized an FR1-ES.");
            return true;
        }

        /// <summary>The team left without it: FR1-ES spits out the corpo data chip it was carrying (none if the
        /// player has no FR1-ES left).</summary>
        private static void TeamGone()
        {
            Gsx.Log.Log("FR1-ES story: the recovery team left empty-handed.");
            if (PlayerHasFries()) SpitChip();
        }

        /// <summary>Her save: she moves into the chip and her bodies go dark (FriesSoul).</summary>
        private static void SpitChip()
        {
            GameItem chip = PlaceChip();
            if (chip == null) return;
            FriesSoul.LeaveBodies();
            FriesStoryWatch.React(Gsx.L("fries_chip"), story: true, from: chip as GameItemElement);
            Gsx.Log.Log("FR1-ES story: FR1-ES spat out a corpo data chip.");
        }

        /// <summary>A new chip of the player's on the counter, where it is seen (the store if full); null if there is no room.</summary>
        public static GameItem PlaceChip()
        {
            GameItem chip = DirectoryMaster.Item(CHIP_ID);
            if (chip == null) return null;
            if (PlayerStore.Instance.TryAddDirectSellingItemToTable(chip, isOwend: true, ignorePerk: true)
                && FriesTrouble.Placed(chip)) return chip;
            chip = DirectoryMaster.Item(CHIP_ID);
            if (chip == null) return null;
            GeneralHelper.SetItemOwned(chip, true);
            GraphUtils.EmporiumTryAdd(chip);
            if (FriesTrouble.Placed(chip)) return chip;
            Gsx.Log.Log("FR1-ES story: no room anywhere for the data chip.");
            return null;
        }

        // ---- the data chip ------------------------------------------------------------------------------------

        public static void RegisterItems(ModItemDirectory dir) => dir.Add(CHIP_ID, CreateChip);

        private static GameItem CreateChip()
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(CHIP_ID).SetSpriteAndShapeFromMod(Gsx.MOD_ID, CHIP_ID);
            chip.name = Gsx.L(CHIP_ID + "_name");
            chip.shortDescription = Gsx.L(CHIP_ID + "_desc");
            chip.flavorText = Gsx.L(CHIP_ID + "_flavor");
            chip.SetValue(CHIP_VALUE);
            ContrabandHelper.InitContrabandItem(chip, CHIP_CONTRABAND);
            AudioHelper.InitTinyItem(chip);
            FriesSoul.SetUpChip(chip);
            return chip;
        }

        private static void End(int ending)
        {
            Set(KEY_STAGE, STAGE_OVER);
            Set(KEY_ENDING, ending);
            if (ending == END_LIED) FriesStoryWatch.React(Gsx.L("fries_claim_lied"), story: true);
            Gsx.Log.Log("FR1-ES story over: ending " + ending + ".");
        }

        /// <summary>The claimant takes one FR1-ES (the one on screen first); what is mounted on it comes back to the store,
        /// as the game does for its service guns (GunHelper.ReturnPlayerParts). No gun left: no deal, he comes back.</summary>
        private static void HandOver()
        {
            List<GameItem> all = AllFries().FindAll(GeneralHelper.IsItemOwned);
            if (all.Count == 0)
            {
                Gsx.Log.Log("FR1-ES story: nothing to hand over any more; the claimant will come back.");
                return;
            }
            GiveUp(all.Find(Fries.IsShown) ?? all[0]);
            PlayerStore.Instance.ModCash(RECALL_BOUNTY);
            End(END_GIVEN);
            StoreReputation.ModReputation(UPPER, GIVE_REP);
            if (Get(KEY_MARCO_GONE, 0) == 0) Set(KEY_ANGRY_DAY, Today + RNG.GetRandomInt(ANGRY_MIN_DAYS, ANGRY_MAX_DAYS));
        }

        /// <summary>One FR1-ES leaves the store; what is mounted on it comes back.</summary>
        private static void GiveUp(GameItem gun)
        {
            EmporiumEntry.Instance.DeselectDragItem();
            foreach (GameItem part in gun.FindAllChildItems())
            {
                if (!GeneralHelper.IsItemOwned(part) || GraphUtils.FindParentType<GameItem>(part) != gun) continue;
                GraphUtils.EmporiumTryAdd(part);
                // store full: the part is still mounted and would go with the gun
                if (GraphUtils.FindParentType<GameItem>(part) == gun && !(part is GameItemElement pe && pe.IsDestroyed()))
                    PlayerStore.Instance.TryAddDirectSellingItemToTable(part, isOwend: true, ignorePerk: true);
            }
            gun.Destroy();
        }

        /// <summary>Security answers her beacon: every FR1-ES and her chip leave the store, mounted parts come back. Story settled.</summary>
        public static void SeizeAll()
        {
            foreach (GameItem g in AllFries().FindAll(GeneralHelper.IsItemOwned))
            {
                if (!(g is GameItemElement e && e.IsDestroyed())) GiveUp(g);
            }
            if (Stage < STAGE_OVER) End(END_GIVEN);
        }

        /// <summary>Kept (or a lie its own voice gave away): the claimant reports a stolen prototype.</summary>
        private static void Keep(int ending)
        {
            PlayerStore.Instance?.secData?.CommitCrime("FENCING", RECALL_CRIME);
            foreach (GameItem g in AllFries().FindAll(GeneralHelper.IsItemOwned)) StolenHelper.SetHeat(g, TELL_HEAT);
            End(ending);
            Set(KEY_TEAM_DAY, Today + RNG.GetRandomInt(TEAM_MIN_DAYS, TEAM_MAX_DAYS));
            FriesStoryWatch.React(Gsx.L("fries_team_warn"), story: true);   // the player learns the smuggler's bay works
        }

        // ---- test buttons (Gunsmith dev panel, DevMenu) -------------------------------------------------------

        public static void DevButtons(System.Action<DevWindow.Button> add, System.Action<string, StoreClient> queue)
        {
            add(DevWindow.B("FR1-ES story: Marco tells", () => queue("FR1-ES story: Marco", CreateMarco())));
            add(DevWindow.B("FR1-ES story: claimant", () => queue("FR1-ES story: claimant", CreateClaimant())));
            add(DevWindow.B("FR1-ES: disguised Aug next", () =>
            {
                StoreClient c = ShowcaseHelper.CreateDisplayCaseAugBuyer();
                if (c == null) { Gsx.Log.Log("[dev] no display case buyer to disguise (empty display case?)"); return; }
                c.identifier += "_gsx_dev_aug";
                AugHelper.MakeDisguisedAug(c, AugHelper.RollAugTier());
                queue("disguised Aug", c);
            }, "Next customer: a display-case buyer turned into a disguised Aug."));
            add(DevWindow.B("FR1-ES story: Marco furious", () => queue("FR1-ES story: Marco furious", CreateAngryMarco())));
            add(DevWindow.B("FR1-ES story: claimant's scanner", () => queue("FR1-ES story: scanner", CreateCheck())));
            add(DevWindow.B("FR1-ES story: recovery team", () => queue("FR1-ES story: team", CreateTeam())));
            add(DevWindow.B("FR1-ES story: data chip", SpitChip, "FR1-ES spits out the corpo data chip now."));
            add(DevWindow.B("FR1-ES story: state / reset", DevState));
            add(DevWindow.B("FR1-ES: say every new line", () => FriesStoryWatch.DevSayAll()));
            FriesTrouble.DevButtons(add, queue);
        }

        /// <summary>Logs the story state, then sets it back to the start (seen today).</summary>
        private static void DevState()
        {
            Gsx.Log.Log("[dev] FR1-ES story: stage " + Stage + ", ending " + Ending + ", seen day " + Get(KEY_SEEN_DAY, -1)
                        + ", Marco day " + Get(KEY_MARCO_DAY, -1) + ", claim day " + Get(KEY_CLAIM_DAY, -1)
                        + ", angry day " + Get(KEY_ANGRY_DAY, -1) + ", Marco gone " + Get(KEY_MARCO_GONE, 0)
                        + ", check day " + Get(KEY_CHECK_DAY, -1) + ", team day " + Get(KEY_TEAM_DAY, -1)
                        + ", exposed " + Exposed().Count
                        + ", awake " + Fries.Awake + ", has FR1-ES " + PlayerHasFries() + ", save in " + FriesSoul.Where()
                        + "; reset to stage 0, seen today.");
            Set(KEY_STAGE, STAGE_NONE);
            Set(KEY_ENDING, 0);
            Set(KEY_SEEN_DAY, Today - MARCO_AFTER_DAYS);
            Set(KEY_MARCO_DAY, -1);
            Set(KEY_CLAIM_DAY, -1);
            Set(KEY_CLAIM_VISITS, 0);
            Set(KEY_ANGRY_DAY, -1);
            Set(KEY_MARCO_GONE, 0);
            Set(KEY_CHECK_DAY, -1);
            Set(KEY_TEAM_DAY, -1);
        }

        /// <summary>Every new line key, for the test button.</summary>
        public static IEnumerable<string> AllLineKeys()
        {
            foreach (KeyValuePair<string, int> k in LINES)
                for (int i = 1; i <= k.Value; i++) yield return "fries_" + k.Key + "_" + i;
            for (int n = 1; n <= 3; n++) { yield return "fries_contract_" + n; yield return "fries_permit_" + n; }
            yield return "fries_claim_bye";
            yield return "fries_claim_kept";
            yield return "fries_claim_blurt";
            yield return "fries_claim_lied";
            yield return "fries_chip";
            foreach (string k in FriesSoul.LineKeys) yield return k;
            yield return "fries_team_warn";
            yield return "fries_team_today";
            foreach (string k in FriesTrouble.AllLineKeys()) yield return k;
        }
    }

    /// <summary>Watches the counter for FriesStory (no hook tells when a customer steps up or an inspector leaves) and
    /// holds one reaction until FR1-ES is on screen and quiet. One object for the whole game.</summary>
    internal class FriesStoryWatch : MonoBehaviour
    {
        private static FriesStoryWatch instance;
        private StoreClientInstance lastClient;
        private StoreClient lastBlueprint;
        private string pending;
        private bool pendingStory;
        private GameItemElement pendingFrom;   // who says it when no FR1-ES is on screen (her chip)
        private int pendingDay = -1, day = -1, reactionsToday, heatCheckDay = -1, lastHeatDay = -100;
        private readonly Queue<string> devLines = new Queue<string>();
        private static readonly HashSet<string> reported = new HashSet<string>();

        public static void Ensure()
        {
            if (instance != null) return;
            GameObject go = new GameObject("GsxFriesStory");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<FriesStoryWatch>();
        }

        public static void Shutdown()
        {
            if (instance == null) return;
            Destroy(instance.gameObject);
            instance = null;
        }

        /// <summary>A save loaded or a new game: nothing carries over from the last one.</summary>
        public static void ResetGame()
        {
            if (instance == null) return;
            instance.lastClient = null;
            instance.lastBlueprint = null;
            instance.pending = null;
            instance.pendingStory = false;
            instance.pendingDay = -1;
            instance.pendingFrom = null;
            instance.reactionsToday = 0;
            instance.devLines.Clear();
            instance.day = -1;
            instance.heatCheckDay = -1;
            instance.lastHeatDay = -100;
        }

        /// <summary>Holds a line until it can be said today. Plain reactions are capped per day; story lines are not.</summary>
        public static void React(string line, bool story = false, GameItemElement from = null)
        {
            Ensure();
            if (string.IsNullOrEmpty(line)) return;
            int today = StoreStation.GetDayCounter();
            if (!story)
            {
                if (instance.day == today && instance.reactionsToday >= FriesStory.ReactionsPerDay) return;
                if (instance.pendingStory && instance.pendingDay == today) return;   // the story line goes first
            }
            instance.pending = line;
            instance.pendingStory = story;
            instance.pendingDay = today;
            instance.pendingFrom = from;
        }

        public static void CheckHeatToday()
        {
            Ensure();
            instance.heatCheckDay = StoreStation.GetDayCounter();
        }

        public static void DevSayAll()
        {
            Ensure();
            instance.devLines.Clear();
            foreach (string key in FriesStory.AllLineKeys()) instance.devLines.Enqueue(Gsx.L(key, 0));
        }

        private void Update()
        {
            try { Tick(); }
            catch (System.Exception e)
            {
                if (reported.Add(e.GetType().Name)) Gsx.Log.Error("FR1-ES story watch failed (shown once): " + e);
            }
        }

        private void Tick()
        {
            // Not PlayerStore.Instance == null: that getter makes a new store (see FriesVoice.Tick).
            if (!PlayerStore.HasInstance || EmporiumEntry.Instance == null || StoreStation.Instance == null)
            {
                lastClient = null;
                lastBlueprint = null;
                return;
            }
            int today = StoreStation.GetDayCounter();
            if (today != day)
            {
                day = today;
                reactionsToday = 0;
                if (pendingDay != today) pending = null;
            }
            if (!Fries.Awake) return;
            FriesStory.NoteSeen();

            StoreClientInstance client = PlayerStore.Instance.currentClientInstance;
            if (client != lastClient)
            {
                StoreClient before = lastBlueprint;
                lastClient = client;
                lastBlueprint = client?.GetClientBlueprint();
                OnClientChanged(before, lastBlueprint);
            }

            if (pending == null && devLines.Count == 0 && heatCheckDay != today && !Fries.AnyOwned()) return;
            if (Fries.ScreenOpen() || FriesVoice.Talking) return;
            GameItemElement gun = FriesStory.Speaker() ?? (pending != null && Fries.IsShown(pendingFrom) ? pendingFrom : null);
            if (gun == null) return;
            if (devLines.Count > 0)
            {
                FriesVoice.Say(gun, devLines.Dequeue(), true);
                return;
            }
            if (heatCheckDay == today)
            {
                heatCheckDay = -1;
                if (FriesStory.SecurityClosingIn() && today - lastHeatDay >= FriesStory.HeatEveryDays)
                {
                    lastHeatDay = today;
                    React(FriesStory.Line("heat"));
                }
            }
            if (pending != null && pendingDay == today)
            {
                if (!pendingStory) reactionsToday++;
                string line = pending;
                pending = null;
                pendingStory = false;
                FriesVoice.Say(gun, line, true);
            }
        }

        private void OnClientChanged(StoreClient before, StoreClient now)
        {
            // An inspector just left and a FR1-ES of the player's is still here (hidden, or not recognised).
            if (before != null && before.clientIntent == StoreClient.ClientIntent.INSPECTION && FriesStory.PlayerHasFries())
            {
                React(FriesStory.Line("spared"));
            }
            if (FriesStory.IsShady(now))
            {
                GameItemElement gun = FriesStory.InDisplayCase();
                if (gun != null) FriesStory.CallOut(gun, now);
            }
        }
    }
}

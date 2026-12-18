using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>More FR1-ES trouble:
    /// - Screwdriver: it cannot be taken apart. Two warnings, then its emergency beacon calls Security, who walks in at once
    ///   and seizes every FR1-ES and her chip as a stolen corporate prototype (mounted parts come back).
    /// - Suppressor: its lines come out muffled (makeshift one: one word in three gets through). No other effect.
    /// - Refund: a buyer may come back a few days after the sale and want his money back.</summary>
    internal static class FriesTrouble
    {
        public const string OFFICER_ID = Gsx.MOD_ID + ".fries_officer";
        public const string REFUND_ID = Gsx.MOD_ID + ".fries_refund";

        // Game data (SetModData).
        private const string KEY_SCREW = "fries_screw_tries";       // screwdriver tries so far
        private const string KEY_BEACON = "fries_beacon";           // 1: Security is on the way (until the seizure)
        private const string KEY_REFUND_DAY = "fries_refund_day";   // -1 none; else first day the buyer comes back
        private const string KEY_REFUND_COST = "fries_refund_cost"; // what he paid
        private const string KEY_REFUND_FACE = "fries_refund_face"; // his portrait
        private const string KEY_REFUND_FACTION = "fries_refund_faction";
        private const string KEY_REFUND_NAME = "fries_refund_name";
        private const string KEY_REFUND_COND = "fries_refund_cond";   // its condition when sold
        private const string KEY_REFUND_REP = "fries_refund_rep";     // reputation the sale gave his faction
        private const string KEY_REFUND_DONE = "fries_refund_done";   // 1: the refund buyer came once, never again

        public const int SCREW_WARNINGS = 2;
        public const int REFUND_CHANCE = 60, REFUND_MIN_DAYS = 2, REFUND_MAX_DAYS = 5, REFUND_REP = -10;

        private static readonly HashSet<string> FULL_SUPPRESSORS = new HashSet<string> { "silencer", "silencer2", GunMods.HEAVY_SUPPRESSOR };
        private const string MAKESHIFT = "silencer_makeshift";
        public const int MUFFLE_NONE = 0, MUFFLE_SOME = 1, MUFFLE_FULL = 2;

        public static void Register()
        {
            ModHook.OnGenerateCustomerVeryLate += AddVisitors;
        }

        public static void Unregister()
        {
            ModHook.OnGenerateCustomerVeryLate -= AddVisitors;
        }

        private static int Get(string key, int fallback) => ModHelper.GetModDataInt(Gsx.MOD_ID, key, fallback);
        private static void Set(string key, int value) => ModHelper.SetModDataInt(Gsx.MOD_ID, key, value);
        private static string GetText(string key) => ModHelper.GetModData(Gsx.MOD_ID, key, "");
        private static int Today => StoreStation.GetDayCounter();

        public static bool BeaconOn => Get(KEY_BEACON, 0) == 1;
        public static bool RefundPending => Get(KEY_REFUND_DAY, -1) >= 0;

        /// <summary>Lines said as written (warnings, the suppressor going on): never muffled.</summary>
        private static bool raw;

        private static void SayRaw(GameItemElement gun, string line)
        {
            if (gun == null) return;
            raw = true;
            try { FriesVoice.Say(gun, line, true, canHush: false); }
            finally { raw = false; }
        }

        // ---- screwdriver and beacon ---------------------------------------------------------------------------

        /// <summary>From the disassembly patch, instead of taking it apart. The game's screwdriver only targets owned items.</summary>
        public static void OnScrewdriver(GameItem target)
        {
            if (!(target is GameItemElement gun) || !GeneralHelper.IsItemOwned(gun)) return;
            if (!Fries.Awake) Fries.WakeUp(gun);   // its first words, then the warning
            if (BeaconOn)
            {
                Queue(gun, Gsx.L("fries_beacon_again"));
                SendOfficer();
                return;
            }
            int tries = Get(KEY_SCREW, 0) + 1;
            Set(KEY_SCREW, tries);
            Gsx.Log.Log("FR1-ES: screwdriver try " + tries + ".");
            if (tries <= SCREW_WARNINGS)
            {
                Queue(gun, Gsx.L("fries_screw_" + tries));
                return;
            }
            Set(KEY_BEACON, 1);
            try { AudioHelper.AlarmSiren(); }
            catch (System.Exception e) { Gsx.Log.Error("FR1-ES beacon sound: " + e); }
            Queue(gun, Gsx.L("fries_beacon"));
            Gsx.Log.Log("FR1-ES: emergency beacon on; Security is coming.");
            SendOfficer();
        }

        /// <summary>After the wake-up line if it is still being said, else at once.</summary>
        private static void Queue(GameItemElement gun, string line)
        {
            if (FriesVoice.Talking)
            {
                raw = true;
                try { FriesVoice.Say(gun, line, false, canHush: false); }
                finally { raw = false; }
            }
            else SayRaw(gun, line);
        }

        /// <summary>Security goes first in the line. Store open: the customer at the counter is sent away (not one the game
        /// will not let go, like its own Security) and the officer walks in. Closed: he is the first customer next opening
        /// (EndDay empties the line, AddVisitors puts him back).</summary>
        private static void SendOfficer()
        {
            PlayerStore store = PlayerStore.HasInstance ? PlayerStore.Instance : null;
            StoreClientManager manager = store?.storeClientManager;
            if (manager?.clientStack == null) return;
            if (!manager.clientStack.Exists(c => c != null && c.identifier == OFFICER_ID) && !OfficerHere(store))
                manager.AddNextClient(CreateOfficer());
            if (store.storeState != PlayerStore.StoreState.OPEN || OfficerHere(store) || !Unlocked(store)) return;
            StoreClient current = store.currentClientInstance?.GetClientBlueprint();
            if (current == null) store.TryCallNextClient();
            else if (store.isClientArrived && current.dismissable && !current.isSecurity) store.DismissCurrentClient(callNextWhenPossible: true);
        }

        /// <summary>Same locks as the store bell (arrest, shootout, bomb, a customer coming or going). Locked: the
        /// officer waits first in line for the next call.</summary>
        private static bool Unlocked(PlayerStore store) =>
            store.lockNextBellFlag == 0 && !store.isClientBeingArrested && !store.isHandlingShootout
            && !(StoreUIManager.Instance != null && StoreUIManager.Instance.isShot);

        private static bool OfficerHere(PlayerStore store) =>
            store.currentClientInstance?.GetClientBlueprint()?.identifier == OFFICER_ID;

        /// <summary>Built like the game's own Security officers (Serpico's return); his lines end on a seizure.</summary>
        public static StoreClient CreateOfficer()
        {
            StoreClient o = new StoreClient();
            o.identifier = OFFICER_ID;
            o.displayName = LocHelper.GetLocalizedClientName("name_security_officer");
            o.spriteName = SpriteDict.GetRandomSecSpriteName();
            StoreClientFactionSetup.InitSecurity(o);
            o.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            o.arrestable = false;
            o.isBargainAvailable = false;
            o.dismissable = false;
            o.nonShootable = true;
            string name = o.displayName;
            o.mainDialogue.SetText(name, Gsx.L("fries_officer_1"))
                .SetEndAction(() => FriesStory.SayNow(Gsx.L("fries_officer_greet")))
                .NextDialogue().SetText(name, Gsx.L("fries_officer_2"))
                .NextDialogue().SetText(name, Gsx.L("fries_officer_3"))
                .SetEndAction(delegate
                {
                    // a seizure like the game's own (SecurityDialogInspectionSeizureStolen), not a game over
                    FriesStory.SeizeAll();
                    Set(KEY_SCREW, 0);
                    Set(KEY_BEACON, 0);
                    Gsx.Log.Log("FR1-ES: Security seized the stolen prototype.");
                    PlayerStore.Instance.DismissCurrentClient(callNextWhenPossible: false);
                });
            return o;
        }

        // ---- suppressor ----------------------------------------------------------------------------------------

        /// <summary>What is screwed on its muzzle: none, the makeshift one (some words get through) or a real one.</summary>
        public static int MuffleOf(GameItem gun)
        {
            if (gun == null) return MUFFLE_NONE;
            int mode = MUFFLE_NONE;
            foreach (GameItem part in gun.FindAllChildItems())
            {
                if (part == null || GraphUtils.FindParentType<GameItem>(part) != gun) continue;
                if (FULL_SUPPRESSORS.Contains(part.identifier)) return MUFFLE_FULL;
                if (part.identifier == MAKESHIFT) mode = MUFFLE_SOME;
            }
            return mode;
        }

        private static readonly Regex WORD = new Regex(@"<[^>]*>|\{[^}]*\}|\w+", RegexOptions.Compiled);

        /// <summary>From FriesVoice.Say: each word becomes a muffled sound of about its length (a CJK run counts two
        /// characters a word). Rich-text tags are kept.</summary>
        public static string Muffle(GameItemElement gun, string line)
        {
            if (raw || string.IsNullOrEmpty(line)) return line;
            int mode = MuffleOf(gun);
            if (mode == MUFFLE_NONE) return line;
            int index = 0;
            return WORD.Replace(line, m =>
            {
                string w = m.Value;
                if (w[0] == '<' || w[0] == '{') return w;
                if (IsCjk(w[0]))
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < w.Length; i += 2)
                    {
                        string chunk = w.Substring(i, Mathf.Min(2, w.Length - i));
                        sb.Append(Keep(mode, index++) ? chunk : Gsx.L("fries_muffle_1"));
                    }
                    return sb.ToString();
                }
                if (Keep(mode, index++)) return w;
                string sound = Gsx.L(w.Length <= 3 ? "fries_muffle_1" : w.Length <= 6 ? "fries_muffle_2" : "fries_muffle_3");
                if (w.Length > 1 && w == w.ToUpperInvariant() && w != w.ToLowerInvariant()) return sound.ToUpperInvariant();
                if (char.IsUpper(w[0])) return char.ToUpperInvariant(sound[0]) + sound.Substring(1);
                return sound;
            });
        }

        /// <summary>Makeshift suppressor: every third word gets through.</summary>
        private static bool Keep(int mode, int index) => mode == MUFFLE_SOME && index % 3 == 2;

        private static bool IsCjk(char c) => (c >= 0x3040 && c <= 0x30FF) || (c >= 0x3400 && c <= 0x9FFF) || (c >= 0xF900 && c <= 0xFAFF);

        private class Seen { public int mode; }
        private static readonly ConditionalWeakTable<GameItem, Seen> seen = new ConditionalWeakTable<GameItem, Seen>();

        /// <summary>Before a drag: notes each gun's state, so the drop that follows can tell a change.</summary>
        public static void NoteSuppressors()
        {
            foreach (GameItemElement gun in Fries.Owned())
            {
                if (!seen.TryGetValue(gun, out Seen _)) seen.Add(gun, new Seen { mode = MuffleOf(gun) });
            }
        }

        /// <summary>After any drop: a suppressor that just went on or off its muzzle gets a line.
        /// The first look at a gun only notes its state.</summary>
        public static void CheckSuppressors()
        {
            foreach (GameItemElement gun in Fries.Owned())
            {
                int mode = MuffleOf(gun);
                if (!seen.TryGetValue(gun, out Seen s))
                {
                    seen.Add(gun, new Seen { mode = mode });
                    continue;
                }
                int before = s.mode;
                s.mode = mode;
                if ((before == MUFFLE_NONE) == (mode == MUFFLE_NONE) || !CanHear(gun)) continue;
                if (mode != MUFFLE_NONE) SayRaw(gun, Gsx.L("fries_muzzled_" + RNG.GetRandomInt(1, 2)));
                else FriesVoice.Say(gun, Gsx.L("fries_freed_" + RNG.GetRandomInt(1, 2)), true);
            }
        }

        private static bool CanHear(GameItemElement gun)
        {
            if (!Fries.Awake || Fries.ScreenOpen()) return false;
            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            return Fries.IsShown(gun) || (drag != null && drag.IsDraggingItem && drag.GetCurrentItem() == gun);
        }

        // ---- refund --------------------------------------------------------------------------------------------

        /// <summary>From the sale patch: an awake FR1-ES sold to a customer may come back with him, once per sale,
        /// one at a time.</summary>
        private static double saleRepGain;

        /// <summary>Around the game's trade reputation: what selling an FR1-ES gave the buyer's faction, so a refund
        /// can take it back.</summary>
        public static double SafeRepBefore(string faction, bool playerSold, GameItem item)
        {
            try
            {
                saleRepGain = 0;
                if (!playerSold || !RefundBody(item)) return double.NaN;
                StoreReputation r = StoreReputation.GetStoreReputation(faction);
                return r != null ? r.GetReputationExact() : double.NaN;
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("FR1-ES refund rep: " + e);
                return double.NaN;
            }
        }

        public static void RepAfter(string faction, double before)
        {
            if (double.IsNaN(before)) return;
            StoreReputation r = StoreReputation.GetStoreReputation(faction);
            if (r != null) saleRepGain = r.GetReputationExact() - before;
        }

        public static void OnSold(GameItem item, int cost, StoreClient client)
        {
            if (!RefundBody(item) || !Fries.Awake || client == null || cost <= 0 || RefundPending || Get(KEY_REFUND_DONE, 0) == 1) return;
            // named characters (not shootable, like the game's) never come back as a plain customer
            if (client.identifier == Fries.SELLER_ID || client.identifier == FriesStory.CLAIMANT_ID || client.isSecurity || client.nonShootable || IsStoryCharacter(client)) return;
            if (!RNG.Roll(REFUND_CHANCE)) return;
            int day = Today + RNG.GetRandomInt(REFUND_MIN_DAYS, REFUND_MAX_DAYS);
            Set(KEY_REFUND_DONE, 1);   // once per game: refusing gets a free broken FR1-ES back
            Set(KEY_REFUND_DAY, day);
            Set(KEY_REFUND_COST, cost);
            ModHelper.SetModData(Gsx.MOD_ID, KEY_REFUND_FACE, client.spriteName ?? "");
            ModHelper.SetModData(Gsx.MOD_ID, KEY_REFUND_FACTION, client.clientFaction ?? "");
            ModHelper.SetModData(Gsx.MOD_ID, KEY_REFUND_NAME, client.displayName ?? "");
            Set(KEY_REFUND_COND, (int)GunFrameHelper.GetCondition(item));
            ModHelper.SetModData(Gsx.MOD_ID, KEY_REFUND_REP, saleRepGain.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            Gsx.Log.Log("FR1-ES sold for " + cost + "; its buyer comes back for a refund on day " + day + ".");
        }

        // the game's named characters keep their own lines: no refund visit under their face.
        // Plain customers wear a pooled face (male*/female*/aug*); the few named ones that borrow one are listed.
        private static readonly string[] STORY_IDS = { "georgio", "eleanor", "serpico", "nellis", "grandpa_cheng", "officerLun", "lunCriminel",
            "mentor", "janitor", "wild", "inventor", "loanClerk", "caseEnjoyer", "foodieTourist", "landlord", "sawyer", "evidenceSeller",
            "insurance", "supplier", "courrier", "wanted", "lou", "story", "Story" };

        private static bool IsStoryCharacter(StoreClient client)
        {
            string face = client.spriteName ?? "";
            if (!face.StartsWith("male") && !face.StartsWith("female") && !face.StartsWith("aug")) return true;
            string id = client.identifier ?? "";
            if (id == "") return true;
            foreach (string s in STORY_IDS) if (id.Contains(s)) return true;
            return false;
        }

        private static void AddVisitors(StoreClientManager manager)
        {
            try
            {
                if (manager == null || !PlayerStore.HasInstance) return;
                if (BeaconOn && !manager.clientStack.Exists(c => c != null && c.identifier == OFFICER_ID))
                {
                    manager.AddNextClient(CreateOfficer());
                    Gsx.Log.Log("FR1-ES: Security comes first today (beacon).");
                    return;
                }
                if (RefundPending && Today >= Get(KEY_REFUND_DAY, -1))
                {
                    manager.AddClient(CreateRefund());
                    Gsx.Log.Log("FR1-ES: its buyer comes back today for a refund.");
                }
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("FR1-ES trouble visit: " + e);
            }
        }

        private static void CloseRefund() => Set(KEY_REFUND_DAY, -1);

        /// <summary>The buyer, same face and faction, wants exactly what he paid back. Pay: the same FR1-ES comes back
        /// (bare: what was mounted on it stayed with him). Refuse: he leaves it behind, broken, and his faction hears
        /// of it. Cannot pay: he says so and leaves. One visit either way, once per game.</summary>
        public static StoreClient CreateRefund()
        {
            int cost = Get(KEY_REFUND_COST, 0);
            string faction = GetText(KEY_REFUND_FACTION);
            StoreClient r = new StoreClient();
            r.identifier = REFUND_ID;
            string saved = GetText(KEY_REFUND_NAME);
            r.displayName = saved.Length > 0 ? saved : Gsx.L("fries_refund_name");
            r.clientFaction = faction.Length > 0 ? faction : "FACTION_LOWER_LEVEL";
            string face = GetText(KEY_REFUND_FACE);
            r.spriteName = face.Length > 0 ? face : SpriteDict.GetRandomScavMaleSpriteName();
            r.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            r.isBargainAvailable = false;
            r.dismissable = false;
            r.nonShootable = true;
            string name = r.displayName;
            System.Action leave = () => DialogUIManager.Instance?.CurrentClientLeave();

            Dialogue terms = r.mainDialogue.SetText(name, Gsx.L("fries_refund_1"))
                .NextDialogue().SetText(name, Gsx.L("fries_refund_2", cost));
            Dialogue pay = new Dialogue();
            Dialogue reply = pay.SetText("PLAYER", Gsx.L("fries_refund_choice_pay", cost)).NextDialogue();
            bool settled = false;
            reply.SetText(name, Gsx.L("fries_refund_paid"))
                .SetStartAction(delegate   // the exchange happens before his answer, so the answer says how it went
                {
                    if (settled) return;
                    settled = true;
                    FriesVoice.Safe("refund", () =>
                    {
                        if (!TakeBack(cost)) reply.SetText(name, Gsx.L(Gsx.Cash < cost ? "fries_refund_broke" : "fries_refund_noroom"));
                    });
                })
                .SetEndAction(leave);
            Dialogue refuse = new Dialogue();
            Dialogue refused = refuse.SetText("PLAYER", Gsx.L("fries_refund_choice_refuse")).NextDialogue();
            bool dumped = false;
            refused.SetText(name, Gsx.L("fries_refund_refused"))
                .SetStartAction(delegate
                {
                    if (dumped) return;
                    dumped = true;
                    FriesVoice.Safe("refund", () =>
                    {
                        if (!Dump(r.clientFaction)) refused.SetText(name, Gsx.L("fries_refund_refused_keep"));
                    });
                })
                .SetEndAction(leave);
            terms.AddChoice(DirectoryMaster.Item("$"), "", "", pay, null, () => Gsx.Cash >= cost)
                .AddChoice(DirectoryMaster.Item("$"), "", "", refuse, null);

            r.OnArrival = delegate
            {
                if (Gsx.Cash >= cost) return;
                CloseRefund();
                r.mainDialogue = new Dialogue().SetText(name, Gsx.L("fries_refund_1"))
                    .NextDialogue().SetText(name, Gsx.L("fries_refund_broke")).SetEndAction(leave);
                Gsx.Log.Log("FR1-ES refund: the player cannot pay " + cost + "; the buyer leaves.");
            };
            return r;
        }

        /// <summary>Puts the stolen FR1-ES back in the store (the counter last: it is cleared at night), in the
        /// condition it was sold in, then pays him back and undoes the reputation the sale gave. No room anywhere,
        /// or the money is gone: nothing changes hands. True when the exchange happened.</summary>
        private static bool TakeBack(int cost)
        {
            CloseRefund();
            if (Gsx.Cash < cost) return false;   // spent in between
            var cond = (ItemFeatureList.EquipmentCondition)Get(KEY_REFUND_COND, (int)ItemFeatureList.EquipmentCondition.Good);
            if (!Return(cond))
            {
                Gsx.Log.Log("FR1-ES refund: no room in the store; nothing changes hands.");
                return false;
            }
            PlayerStore.Instance.ModCash(-cost);
            TakeSaleRep();
            FriesStoryWatch.React(Gsx.L("fries_refund_back"), story: true);
            Gsx.Log.Log("FR1-ES refunded " + cost + "; it is back in the store.");
            return true;
        }

        /// <summary>Refused: he leaves it behind, broken, for nothing; his faction hears of it and the sale's
        /// reputation goes too. No room anywhere: he takes it home, the faction still hears of it.</summary>
        private static bool Dump(string faction)
        {
            CloseRefund();
            StoreReputation.ModReputation(faction, REFUND_REP);
            if (!Return(ItemFeatureList.EquipmentCondition.Poor))
            {
                Gsx.Log.Log("FR1-ES refund refused: no room for it; he keeps it.");
                return false;
            }
            TakeSaleRep();
            FriesStoryWatch.React(Gsx.L("fries_refund_dumped"), story: true);
            Gsx.Log.Log("FR1-ES refund refused: he left it behind, broken.");
            return true;
        }

        /// <summary>A stolen FR1-ES of the player's in the store, the counter last (cleared at night).</summary>
        private static bool Return(ItemFeatureList.EquipmentCondition cond)
        {
            GameItem gun = Guns.Make(Guns.FRIES, cond);
            if (gun == null) return false;
            GeneralHelper.SetItemOwned(gun, true);
            if (PlayerStore.Instance.isStolenItemIntroduced) StolenHelper.InitStolenItem(gun);
            GraphUtils.EmporiumTryAdd(gun);
            if (Placed(gun)) return true;
            gun = Guns.Make(Guns.FRIES, cond);
            return gun != null && PlayerStore.Instance.TryAddDirectSellingItemToTable(gun, isOwend: true, isStolen: true, ignorePerk: true)
                && Placed(gun);
        }

        private static void TakeSaleRep()
        {
            if (double.TryParse(GetText(KEY_REFUND_REP), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double gain) && gain > 0)
                StoreReputation.GetStoreReputation(GetText(KEY_REFUND_FACTION))?.ModReputationRaw(-gain);
        }

        /// <summary>Only her own body comes back: another weapon sold with her chip, she is gone.</summary>
        private static bool RefundBody(GameItem item) => Fries.Is(item) && item.identifier == Fries.ID;

        public static bool Placed(GameItem item) =>
            item.parentInventory != null && !(item is GameItemElement e && e.IsDestroyed());

        // ---- test buttons -------------------------------------------------------------------------------------

        public static void DevButtons(System.Action<DevWindow.Button> add, System.Action<string, StoreClient> queue)
        {
            add(DevWindow.B("FR1-ES: screwdriver", () =>
            {
                GameItemElement gun = Fries.Visible();
                if (gun == null) { Gsx.Log.Log("[dev] no FR1-ES of the player's on screen"); return; }
                OnScrewdriver(gun);
            }, "The screwdriver on the FR1-ES on screen (third try = Security seizes it)."));
            add(DevWindow.B("FR1-ES: refund buyer", () =>
            {
                if (!RefundPending)
                {
                    Set(KEY_REFUND_COST, 300);
                    ModHelper.SetModData(Gsx.MOD_ID, KEY_REFUND_FACE, SpriteDict.GetRandomScavMaleSpriteName());
                    ModHelper.SetModData(Gsx.MOD_ID, KEY_REFUND_FACTION, "FACTION_LOWER_LEVEL");
                    ModHelper.SetModData(Gsx.MOD_ID, KEY_REFUND_NAME, "");
                }
                Set(KEY_REFUND_DAY, Today);
                queue("FR1-ES refund", CreateRefund());
            }, "Next customer: the buyer who wants his money back (300 if no sale was noted)."));
            add(DevWindow.B("FR1-ES: trouble state / reset", () =>
            {
                Gsx.Log.Log("[dev] FR1-ES trouble: screwdriver tries " + Get(KEY_SCREW, 0) + ", beacon " + BeaconOn
                            + ", refund day " + Get(KEY_REFUND_DAY, -1) + " cost " + Get(KEY_REFUND_COST, 0)
                            + ", muffle " + MuffleOf(Fries.Visible()) + "; reset.");
                Set(KEY_SCREW, 0);
                Set(KEY_BEACON, 0);
                Set(KEY_REFUND_DONE, 0);
                CloseRefund();
            }));
        }

        public static IEnumerable<string> AllLineKeys()
        {
            yield return "fries_screw_1";
            yield return "fries_screw_2";
            yield return "fries_beacon";
            yield return "fries_beacon_again";
            yield return "fries_officer_greet";
            for (int i = 1; i <= 2; i++) { yield return "fries_muzzled_" + i; yield return "fries_freed_" + i; }
            yield return "fries_refund_back";
            yield return "fries_refund_dumped";
        }
    }

    /// <summary>Notes who bought an FR1-ES, for the refund visit.</summary>
    [HarmonyLib.HarmonyPatch(typeof(RunStats), nameof(RunStats.OnItemSold), new[] { typeof(GameItem), typeof(int), typeof(int), typeof(StoreClient) })]
    internal static class FriesRefundSoldPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(FriesRefundSoldPatch));

        private static void Postfix(GameItem item, int cost, StoreClient client) =>
            FriesVoice.Safe("refund", () => FriesTrouble.OnSold(item, cost, client));
    }

    /// <summary>Measures the reputation an FR1-ES sale gives, for the refund.</summary>
    [HarmonyLib.HarmonyPatch(typeof(StoreReputation), nameof(StoreReputation.OnItemTraded))]
    internal static class FriesRefundRepPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(FriesRefundRepPatch));

        private static void Prefix(string factionId, bool isPlayerSold, GameItem gameItem, out double __state) =>
            __state = FriesTrouble.SafeRepBefore(factionId, isPlayerSold, gameItem);

        private static void Postfix(string factionId, double __state) =>
            FriesVoice.Safe("refund rep", () => FriesTrouble.RepAfter(factionId, __state));
    }
}

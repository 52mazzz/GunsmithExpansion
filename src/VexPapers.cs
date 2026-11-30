using System;
using System.Collections.Generic;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>
    /// Vex's buyers keep coming once the gun permit of their tier is held, next to the game's legal buyer:
    ///  - the tier still needs Vex's cover (reputation or lucky cat) and her cat in the display case; with the permit
    ///    the base chance is halved (the legal buyer stays the main one);
    ///  - they have no papers: a permit-covered gun sold to one counts as if it had no permit. The game checks no
    ///    permit at the sale and a covered gun is no contraband (PermitHelper), so the crime is added here with the
    ///    game's own formula (SecData.CheckSoldContraband), from the delivery postfix the mod already has;
    ///  - the order screen says so before the sale (GunOrderRowsPatch).
    /// </summary>
    internal static class VexPapers
    {
        /// <summary>Share of the base chance kept while the permit is held: 50 / 40 / 35 -> 25 / 20 / 17.</summary>
        public const int PERMIT_STREAM_PERCENT = 50;

        /// <summary>Tier n has both buyers: the game's (permit) and Vex's (her cover).</summary>
        public static bool BothStreams(int n) =>
            n >= 1 && n <= 3 && n <= Progression.Tier && Progression.HasPermit(n) && Progression.HasBlackMarketCover(n);

        public static bool AnyBothStreams() => BothStreams(1) || BothStreams(2) || BothStreams(3);

        public static int PermitBase(int baseChance) => baseChance * PERMIT_STREAM_PERCENT / 100;

        /// <summary>The crimes this delivery to the client at the counter adds: the game's own for contraband
        /// (ours = false), and the same for a permit-covered item, which the game skips (ours = true).</summary>
        private static List<(string crime, int amount, bool ours)> Crimes(GunOrderData order, GameItem gun)
        {
            var list = new List<(string, int, bool)>();
            StoreClient client = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint();
            SecData sec = PlayerStore.Instance?.secData;
            if (order == null || gun == null || sec == null || client == null || client.isNoContributeToEvidence) return list;
            // What the game checks (NegociationUIManager, GUNSMITH): the gun, or the player's parts on a serviced gun.
            List<GameItem> sold = order.isServiceOrder ? GunHelper.GetPlayerParts(gun) : new List<GameItem> { gun };
            if (sold == null) return list;
            foreach (GameItem item in sold)
            {
                if (item == null) continue;
                bool contraband = item.IsTag("CONTRABAND_ITEM_TAG");
                if (!contraband && ContrabandHelper.GetRestrictedLevel(item) <= 0) continue;
                string crime = item.IsGameItemType("SUBSTANCE") ? "DRUG_TRAFFICKING"
                    : item.IsGameItemType("WEAPON") ? "WEAPON_TRAFFICKING"
                    : item.IsGameItemType("ACCESS_CARD") ? "CARD_TRAFFICKING" : "CONTRABAND_TRAFFICKING";
                list.Add((crime, sec.ApplyCrimeModifier(client, (int)item.GetNegociatedValue()), !contraband));
            }
            return list;
        }

        /// <summary>An order was delivered: for one of Vex's buyers, the covered items count like unpermitted ones.</summary>
        internal static void OnDelivered(GunOrderData order)
        {
            try
            {
                if (Progression.CurrentShadyBuyerTier() <= 0) return;
                foreach ((string crime, int amount, bool ours) in Crimes(order, GunOrderData.ResolveOrderGun()))
                {
                    if (!ours || amount <= 0) continue;
                    PlayerStore.Instance.secData.CommitCrime(crime, amount);
                    Gsx.Log.Log("Vex's buyer, no papers: " + crime + " +" + amount + " for a permit-covered item.");
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex's buyers (papers): " + e);
            }
        }

        /// <summary>SecData.CommitCrime's own start perks, to show the amount the Security file will hold.</summary>
        private static int Counted(int amount)
        {
            if (StartingPerk.IsIntimidating()) amount = RNG.MultiplyAndRound(amount, 0.67f);
            if (StartingPerk.IsBlabbermouth()) amount = RNG.MultiplyAndRound(amount, 1.33f);
            return amount;
        }

        /// <summary>Order screen row for one of Vex's buyers: what the sale adds to the Security file, written like
        /// the file (crime name, amount), the amount red like the game's unmet values. Null when it adds nothing.</summary>
        internal static string OrderRow(GunOrderData order, GameItem gun)
        {
            if (order == null || Progression.CurrentShadyBuyerTier() <= 0) return null;
            SecData sec = PlayerStore.Instance?.secData;
            StoreClient client = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint();
            if (sec == null || client == null || client.isNoContributeToEvidence) return null;
            if (gun == null)
            {
                return order.isServiceOrder ? null : Gsx.L("shady_buyer_papers_row", sec.GetCrimeString("WEAPON_TRAFFICKING"));
            }
            string first = null;
            int total = 0;
            foreach ((string crime, int amount, bool _) in Crimes(order, gun))
            {
                if (first == null) first = crime;
                total += Counted(amount);
            }
            if (first == null || total <= 0) return null;
            string red = ColorUtility.ToHtmlStringRGB(TabletStyle.RED);
            return Gsx.L("shady_buyer_papers_row", sec.GetCrimeString(first)) + " <color=#" + red + ">(" + TabletUI.Credits(total) + ")</color>";
        }

        /// <summary>F9, after the permits: Vex's cover of every tier and her three cats in the display case.</summary>
        internal static void DevBothStreams()
        {
            int missing = Progression.BLACK_MARKET_REP[3] - Progression.BlackMarketRep;
            if (missing > 0) StoreReputation.ModReputationRaw("FACTION_BLACK_MARKET", missing, false);
            VexCats.DevHoldAll();
        }

        /// <summary>F9: the Security file and what each tier's cat draws today.</summary>
        internal static string DevReport()
        {
            SecData sec = PlayerStore.Instance?.secData;
            string text = "evidence " + (sec != null ? sec.evidenceLevel : -1) + ", crimes " + (sec != null ? sec.GetTotalCrimeValue() : -1);
            for (int n = 1; n <= 3; n++)
            {
                text += "; tier " + n + ": " + (BothStreams(n) ? "both streams, cat " + Progression.ShadyBuyerChance(n) + "%"
                    : Progression.IsShadyStream(n) ? "Vex only, cat " + Progression.ShadyBuyerChance(n) + "%"
                    : Progression.HasPermit(n) ? "permit only" : "closed");
            }
            return text;
        }
    }
}

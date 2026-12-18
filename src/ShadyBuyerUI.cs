using System.Reflection;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>Extra rows in the gun order screen, written like the order's own rows:
    ///  - "Vex's client +25%": marks buyers Vex sent (Progression.CreateShadyBuyer), also announced in the night report;
    ///  - less-lethal guns (LessLethal.OrderRow): why a rubber-round gun is refused, or that a conversion wants the kit;
    ///  - made-to-order gun (Commission.cs): the deposit already paid.</summary>
    [HarmonyPatch(typeof(NegociationUIManager), "BuildGunOrder", new[] { typeof(StoreClient), typeof(bool) })]
    internal static class GunOrderRowsPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(GunOrderRowsPatch));

        private static readonly MethodInfo Row = AccessTools.Method(typeof(NegociationUIManager), "GunRequirementRow",
            new[] { typeof(string), typeof(bool), typeof(string) });

        private static void Postfix(NegociationUIManager __instance, StoreClient storeClient)
        {
            try
            {
                GunOrderData order = storeClient?.gunOrderData;
                if (Row == null || order == null) return;
                GameItem gun = GunOrderData.ResolveOrderGun();
                string lessLethal = LessLethal.OrderRow(order, gun, out bool kitMet);
                if (lessLethal != null)
                {
                    Row.Invoke(__instance, new object[] { lessLethal, kitMet, "" });
                }
                if (Commission.IsActive(order))
                {
                    Row.Invoke(__instance, new object[] { Gsx.L("commission_order_row"), true, "-" + TabletUI.Credits(Commission.Deposit) });
                }
                string patron = Patron.OrderRow(order, gun, out bool patronMet);
                if (patron != null) Row.Invoke(__instance, new object[] { patron, patronMet, "" });
                if (Progression.CurrentShadyBuyerTier() > 0)
                {
                    bool met = gun != null && order.IsAccepted();
                    Row.Invoke(__instance, new object[] { Gsx.L("shady_buyer_order_row"), met, "+" + Progression.SHADY_PREMIUM_PERCENT + " %" });
                    string papers = VexPapers.OrderRow(order, gun);   // what the sale adds to the Security file
                    if (papers != null) Row.Invoke(__instance, new object[] { papers, false, "" });
                }
                // the pay was raised to the gun's own worth (ShadyPremiumPatch): say why the total is above the price
                if (gun != null && order.IsAccepted() && !order.isServiceOrder && !order.isBestOrder)
                {
                    int worth = ShadyPremiumPatch.OwnWorth(gun);
                    if (worth > 0 && order.GetCreditReward(gun) == worth)
                        Row.Invoke(__instance, new object[] { Gsx.L("order_worth_row"), true, TabletUI.Credits(worth) });
                }
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(GunOrderRowsPatch), e);
            }
        }
    }
}

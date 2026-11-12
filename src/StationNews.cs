namespace GunsmithExpansion
{
    /// <summary>Vex follows the station's news: faction operations (StoreOperationManager, read with
    /// StoreEventManager.IsEventActive) change her armory and the store's gun buyers.
    ///  - Illegal weapon shipment (bm_illegal_weapon_shipment; the game cuts weapon and ammo prices by 35%): Vex runs
    ///    "Fresh Shipment" (-20% for two nights). Reselling earns nothing more, the market is down too.
    ///  - Security crackdown or martial law (thieves bring no guns): Vex is "Closed" for the night, like her Raid.
    ///  - Lower Levels gang war (bm_gang_war): one more gun buyer every other day, the game's own with gun permit I,
    ///    else one of Vex's (black market route, contract I).
    /// Both armory events roll before Vex's own and only start while the operation runs (canStart).</summary>
    internal static class StationNews
    {
        public const string SHIPMENT = Gsx.MOD_ID + ".vex_shipment";
        public const string LOCKDOWN = Gsx.MOD_ID + ".vex_lockdown";
        public const int SHIPMENT_DISCOUNT = 20;

        private const string OP_SHIPMENT = "bm_illegal_weapon_shipment";
        private const string OP_GANG_WAR = "bm_gang_war";
        private static readonly string[] OP_LOCKDOWN = { "crackdown", "sec_martial_law" };

        private const float SHIPMENT_CHANCE = 60f;
        private const float LOCKDOWN_CHANCE = 50f;
        private const int GANG_WAR_BUYER_CHANCE = 50;
        private const string KEY_GANG_WAR_DAY = "gang_war_buyer_day";

        public static bool IsOperationActive(string id) =>
            StoreStation.Instance?.storeEventManager != null && StoreStation.Instance.storeEventManager.IsEventActive(id);

        private static bool IsLockdown()
        {
            foreach (string id in OP_LOCKDOWN)
            {
                if (IsOperationActive(id)) return true;
            }
            return false;
        }

        /// <summary>Called by VexEvents.Register before Vex's own events.</summary>
        public static void RegisterEvents()
        {
            string loc = NightShop.LOCATION_ID;
            ModHelper.AddAfterhourEvent(Gsx.MOD_ID, LOCKDOWN, loc,
                title: () => LocHelper.GetLocalizedMechanic("mech_afterhour_event_jackson_closed_title"),
                durationDays: 1,
                description: Gsx.Localized("event_vex_lockdown_desc"),
                dailyChancePercent: LOCKDOWN_CHANCE,
                tone: AfterhourEventTone.Bad,
                closesLocation: true,
                canStart: IsLockdown);

            ModHelper.AddAfterhourEvent(Gsx.MOD_ID, SHIPMENT, loc,
                title: () => LocHelper.GetLocalizedMechanic("mech_afterhour_event_fresh_dump_title"),
                durationDays: 2,
                description: Gsx.Localized("event_vex_shipment_desc"),
                effects: new[]
                {
                    ModHelper.AfterhourEffect(() => LocHelper.GetLocalizedMechanic("mech_afterhour_effect_prices_lower", (float)SHIPMENT_DISCOUNT),
                        VexEvents.PRICE_KEY, -SHIPMENT_DISCOUNT, AfterhourEffectPolarity.Good),
                },
                dailyChancePercent: SHIPMENT_CHANCE,
                canStart: () => IsOperationActive(OP_SHIPMENT));
        }

        public static void Register() => ModHook.OnGenerateCustomerNormal += AddGangWarBuyer;

        public static void Unregister() => ModHook.OnGenerateCustomerNormal -= AddGangWarBuyer;

        private static void AddGangWarBuyer(StoreClientManager manager)
        {
            try
            {
                if (!IsOperationActive(OP_GANG_WAR)) return;
                int day = StoreStation.GetDayCounter();
                if (ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_GANG_WAR_DAY, -1) == day) return;
                ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_GANG_WAR_DAY, day);
                bool legal = Progression.HasPermit(1);
                if (!legal && Progression.ShadyTier < 1) return;
                if (!RNG.Roll(GANG_WAR_BUYER_CHANCE)) return;
                manager.AddClient(Progression.ExtraBuyer(1, shady: !legal, Progression.SOURCE_NEWS));   // own id: ClientGenCheck keeps one per id
                Gsx.Log.Log("Gang war: one more Lower Levels gun buyer today.");
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("Gang war buyer: " + e);
            }
        }
    }
}

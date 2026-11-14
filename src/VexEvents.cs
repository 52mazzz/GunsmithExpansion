namespace GunsmithExpansion
{
    /// <summary>Events at Vex's Armory through the game's afterhour events (ModHelper.AddAfterhourEvent), which the game
    /// rolls each morning (AfterhourEvents.OnNewDay) and saves; one at a time.
    /// - Raid: the armory is closed for one night.
    /// - Discount: -15% on Vex's prices for one night (NightShop.PriceOf).
    /// - Special stock: an Aurora on the board for two nights at 1.5 x its value, from tier 2.
    /// - Syndicate stock (ProbablyNuclear enabled): its guns and rounds for two nights, from tier 2.
    /// No price event on guns: the game already has seven.</summary>
    internal static class VexEvents
    {
        public const string RAID = Gsx.MOD_ID + ".vex_raid";
        public const string DISCOUNT = Gsx.MOD_ID + ".vex_discount";
        public const string SPECIAL = Gsx.MOD_ID + ".vex_special_stock";
        public const string SYNDICATE = Gsx.MOD_ID + ".vex_syndicate_stock";

        public const string PRICE_KEY = "gsx_vex_price";   // percent added to Vex's prices
        public const int DISCOUNT_PERCENT = 15;
        public const int AURORA_PRICE = 1575;               // value 900 x 1.75, like her other guns

        // Daily chances (%), rolled by the game in this order; one event at a time.
        private const float RAID_CHANCE = 5f;
        private const float DISCOUNT_CHANCE = 7f;
        private const float SPECIAL_CHANCE = 7f;
        private const float SYNDICATE_CHANCE = 5f;

        public static void Register()
        {
            // The station's news first (StationNews.cs): they only start while a faction operation runs.
            StationNews.RegisterEvents();
            string loc = NightShop.LOCATION_ID;
            ModHelper.AddAfterhourEvent(Gsx.MOD_ID, RAID, loc,
                title: Gsx.Localized("event_vex_raid_title"),
                durationDays: 1,
                description: Gsx.Localized("event_vex_raid_desc"),
                dailyChancePercent: RAID_CHANCE,
                tone: AfterhourEventTone.Bad,
                closesLocation: true);

            ModHelper.AddAfterhourEvent(Gsx.MOD_ID, DISCOUNT, loc,
                title: () => LocHelper.GetLocalizedMechanic("mech_afterhour_event_discount_title"),
                durationDays: 1,
                effects: new[]
                {
                    ModHelper.AfterhourEffect(() => LocHelper.GetLocalizedMechanic("mech_afterhour_effect_prices_lower", (float)DISCOUNT_PERCENT),
                        PRICE_KEY, -DISCOUNT_PERCENT, AfterhourEffectPolarity.Good),
                },
                dailyChancePercent: DISCOUNT_CHANCE);

            ModHelper.AddAfterhourEvent(Gsx.MOD_ID, SPECIAL, loc,
                title: () => LocHelper.GetLocalizedMechanic("mech_afterhour_event_special_stock_title"),
                durationDays: 2,
                description: Gsx.Localized("event_vex_special_desc"),
                effects: new[]
                {
                    ModHelper.AfterhourEffect(() => LocHelper.GetLocalizedMechanic("mech_afterhour_effect_rare_stock"),
                        null, 0f, AfterhourEffectPolarity.Good),
                },
                dailyChancePercent: SPECIAL_CHANCE,
                canStart: () => Progression.Tier >= 2);

            // ProbablyNuclear enabled: Syndicate gear on her board for two nights (ProbablyNuclear.SyndicateStock).
            ModHelper.AddAfterhourEvent(Gsx.MOD_ID, SYNDICATE, loc,
                title: () => LocHelper.GetLocalizedMechanic("mech_afterhour_event_special_stock_title"),
                durationDays: 2,
                description: Gsx.Localized("event_vex_syndicate_desc"),
                effects: new[]
                {
                    ModHelper.AfterhourEffect(() => LocHelper.GetLocalizedMechanic("mech_afterhour_effect_rare_stock"),
                        null, 0f, AfterhourEffectPolarity.Good),
                },
                dailyChancePercent: SYNDICATE_CHANCE,
                canStart: () => ProbablyNuclear.Enabled && Progression.Tier >= 2);
        }

        public static void Unregister() => ModHelper.RemoveAfterhourEvents(Gsx.MOD_ID);

        public static bool IsActive(string id) => ModHelper.IsAfterhourEventActive(id);

        public static float PriceModifier => ModHelper.GetAfterhourModifier(NightShop.LOCATION_ID, PRICE_KEY);
    }
}

using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>Vex visits the store once, like Dr. Jackson's introduction: she presents herself and her night armory, which
    /// opens after her visit or a signed contract. The two Gunsmith starts have scripted timing. On other starts
    /// she joins the day's customers once the player has taken up gun work, or after a week.</summary>
    internal static class VexIntro
    {
        public const int INTRO_DAY = 3;   // base-game Gunsmith start
        private const int FALLBACK_DAY = 7;   // other starts
        private const string KEY_INTRODUCED = "vex_introduced";
        private const string KEY_QUEUED_DAY = "vex_intro_queued_day";
        private const string KEY_RETIRED_GUNSMITH_DAY = "vex_retired_gunsmith_day";
        public const string SPRITE_KEY = "gsx_vex";   // her customer portrait
        private const int LINES = 15;   // short bubbles, like Dr. Jackson's introduction
        private const int CARD_LINE = 14;   // "here's my card": the card lands on the counter as that line ends (like Joe Wild)

        public static bool Introduced =>
            ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_INTRODUCED, false) || Progression.AnySigned;

        /// <summary>Vex knows the player (scenario, contract signed, old save): no store visit needed.</summary>
        public static void MarkIntroduced() => ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_INTRODUCED, true);

        public static void Register()
        {
            ModHook.OnNetworkUpgradeUnlocked += OnUpgradeUnlocked;
            ModHook.OnGenerateCustomerNormal += OnGenerateCustomers;
        }

        public static void Unregister()
        {
            ModHook.OnNetworkUpgradeUnlocked -= OnUpgradeUnlocked;
            ModHook.OnGenerateCustomerNormal -= OnGenerateCustomers;
        }

        private static void OnUpgradeUnlocked(string id)
        {
            // Customers are generated at shutter opening, which can be after a morning purchase.
            if (id == "RETIRED_GUNSMITH")
                ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_RETIRED_GUNSMITH_DAY, StoreStation.GetDayCounter());
        }

        private const string KEY_VISITED = "vex_visited";

        private static void OnGenerateCustomers(StoreClientManager manager)
        {
            int day = StoreStation.GetDayCounter();
            // The Clandestine Gunsmith works for Vex from day 1 but has never met her: she comes first thing on day 1,
            // or the next day for a run already under way.
            bool scenario = ModHelper.IsStartingScenario(Perks.SCENARIO);
            if (scenario ? ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_VISITED, false) : Introduced) return;
            if (!scenario && !ReadyForVisit(day)) return;
            if (ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_QUEUED_DAY, -1) == day) return;   // once a day
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_QUEUED_DAY, day);
            if (scenario) manager.AddNextClient(CreateIntro());   // before her first buyer
            else manager.AddClient(CreateIntro());
            Gsx.Log.Log("Vex comes by the store today (day " + day + ").");
        }

        private static bool ReadyForVisit(int day)
        {
            if (PlayerStore.Instance.IsGunsmithStart()) return day >= INTRO_DAY;
            if (Commission.HasAcceptedOrder) return true;
            // Fallbacks so she is never missed: a firearm permit, or one week in.
            return day >= FALLBACK_DAY || Progression.HasPermit(1) || Progression.OrderPoints > 0 || (NetworkUpgrade.IsRetiredGunsmithUnlocked()
                && day > ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_RETIRED_GUNSMITH_DAY, -1));
        }

        private static StoreClient CreateIntro()
        {
            ArmoryRecipes.Prepare();   // her portrait, in the game's portrait dictionary
            StoreClient client = new StoreClient();
            client.identifier = Gsx.MOD_ID + ".vex_intro";
            client.displayName = Gsx.L("shop_vex_name");
            client.spriteName = SPRITE_KEY;
            client.clientFaction = "FACTION_BLACK_MARKET";
            client.nonShootable = true;
            client.isBargainAvailable = false;
            client.dismissable = false;   // she says her piece, like Dr. Jackson
            client.clientIntent = StoreClient.ClientIntent.DIALOGUE;

            Dialogue d = client.mainDialogue.SetText(client.displayName, Gsx.L("vex_intro_1"));
            for (int i = 2; i <= LINES; i++)
            {
                d = d.NextDialogue().SetText(client.displayName, Gsx.L("vex_intro_" + i));
                // her business card (phone line, VexPhone.cs), on the counter, then one last line
                if (i == CARD_LINE) d.SetEndAction(() => VexPhone.GiveCard(atStore: true));
            }
            d.SetEndAction(delegate
            {
                MarkIntroduced();
                ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_VISITED, true);
                VexPoster.Refresh();   // her poster goes up over the Nutrifruit one as she leaves
                client.dismissable = true;
                DialogUIManager.Instance.CurrentClientLeave();
            });
            return client;
        }
    }
}

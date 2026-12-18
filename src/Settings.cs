namespace GunsmithExpansion
{
    /// <summary>The mod's settings in the game's Mods menu (ModHelper.GetConfig, saved in ModConfigs/gunsmith_expansion.json,
    /// no restart): how often the mod's order kinds replace the game's, from which day, and how often the Gun Tinkerer comes.</summary>
    internal static class Settings
    {
        public const int ORDER_SHARE_MAX = 40, ORDER_DAY_MAX = 30, TINKERER_RATE_MAX = 200;

        private static ConfigEntry<int> orderShare, orderDay, tinkererRate;
        private static ConfigEntry<bool> finishNotice;

        /// <summary>Called once the mod's assets are loaded (OnModAssetsLoaded); from OnEnable the texts are not found yet.</summary>
        public static void Register()
        {
            ModHook.OnModAssetsLoaded -= OnAssets;
            ModHook.OnModAssetsLoaded += OnAssets;
        }

        private static void OnAssets(LoadedMod mod)
        {
            if (mod?.Manifest?.ID != Gsx.MOD_ID || orderShare != null) return;
            ModHook.OnModAssetsLoaded -= OnAssets;
            Define();
        }

        private static void Define()
        {
            try
            {
                ModConfig config = ModHelper.GetConfig(Gsx.MOD_ID);
                string section = Gsx.L("config_section");
                orderShare = config.Define("mod_order_share", Workshop.MOD_ORDER_CHANCE, section, Gsx.Localized("config_order_share"),
                    0, ORDER_SHARE_MAX, Gsx.Localized("config_order_share_tip"));
                orderDay = config.Define("mod_order_day", 1, section, Gsx.Localized("config_order_day"),
                    1, ORDER_DAY_MAX, Gsx.Localized("config_order_day_tip"));
                tinkererRate = config.Define("tinkerer_rate", 100, Gsx.L("config_section_clients"), Gsx.Localized("config_tinkerer_rate"),
                    0, TINKERER_RATE_MAX, Gsx.Localized("config_tinkerer_rate_tip"));
                finishNotice = config.Define("finish_notice", true, Gsx.L("config_section_finish"), Gsx.Localized("config_finish_notice"),
                    Gsx.Localized("config_finish_notice_tip"));
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("Settings not registered: " + e);
            }
        }

        /// <summary>% of each tier's non-service orders that become one of the mod's (Workshop.ModOrderPatch).</summary>
        public static int OrderShare => Clamp(orderShare?.Value ?? Workshop.MOD_ORDER_CHANCE, 0, ORDER_SHARE_MAX);

        public static int OrderDay => Clamp(orderDay?.Value ?? 1, 1, ORDER_DAY_MAX);

        /// <summary>The Gun Tinkerer's daily chances, in % of the normal ones (Workshop.TinkererChance).</summary>
        public static int TinkererRate => Clamp(tinkererRate?.Value ?? 100, 0, TINKERER_RATE_MAX);

        /// <summary>The finish unlock notice and its ping (Finish.Notify).</summary>
        public static bool FinishNotice => finishNotice?.Value ?? true;

        private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }
}

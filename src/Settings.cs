namespace GunsmithExpansion
{
    /// <summary>The mod's settings in the game's Mods menu (ModHelper.GetConfig, saved in ModConfigs/gunsmith_expansion.json,
    /// no restart): how often the mod's order kinds replace the game's, and from which day.</summary>
    internal static class Settings
    {
        public const int ORDER_SHARE_MAX = 40, ORDER_DAY_MAX = 30;

        private static ConfigEntry<int> orderShare, orderDay;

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
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("Settings not registered: " + e);
            }
        }

        /// <summary>% of each tier's non-service orders that become one of the mod's (Workshop.ModOrderPatch).</summary>
        public static int OrderShare => Clamp(orderShare?.Value ?? Workshop.MOD_ORDER_CHANCE, 0, ORDER_SHARE_MAX);

        public static int OrderDay => Clamp(orderDay?.Value ?? 1, 1, ORDER_DAY_MAX);

        private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }
}

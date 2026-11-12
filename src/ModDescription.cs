using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>The Mods menu shows the manifest description untranslated (ModUIManager.ShowMod); once the mod runs,
    /// its entry gets mod_description in the player's language.</summary>
    [HarmonyPatch(typeof(ModUIManager), "ShowMod", new[] { typeof(LoadedMod) })]
    internal static class ModDescriptionPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(ModDescriptionPatch));

        private static void Prefix(LoadedMod mod)
        {
            try
            {
                if (mod?.Manifest == null || mod.Manifest.ID != Gsx.MOD_ID) return;
                string text = Gsx.L("mod_description");
                if (text != "mod_description")
                {
                    mod.Manifest.Description = text;
                }
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(ModDescriptionPatch), e);
            }
        }
    }
}

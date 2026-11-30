using HarmonyLib;

namespace GunsmithExpansion
{
    internal static class Makers
    {
        public const string VANTA = "gsx_vanta";
        public const string REDBRIAR = "gsx_redbriar";

        public static string NameKey(string maker)
        {
            switch (maker)
            {
                case VANTA: return "corpo_name_vanta";
                case REDBRIAR: return "corpo_name_redbriar";
                default: return null;
            }
        }
    }

    /// <summary>Cosmetic: draws the maker line. DisplayManufacturer knows only vanilla makers and no ModHook covers it.</summary>
    [HarmonyPatch(typeof(GameItem), nameof(GameItem.DisplayManufacturer), new[] { typeof(RichTextBuilder), typeof(string) })]
    internal static class MakerNamePatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(MakerNamePatch));

        private static void Postfix(RichTextBuilder builder, string manufacturer)
        {
            try
            {
                string key = Makers.NameKey(manufacturer);
                if (key != null)
                {
                    var color = manufacturer == Makers.REDBRIAR ? RenderHandler.ColorPalette.VeryLightRed : RenderHandler.ColorPalette.Yellow;
                    builder.AddLine(Gsx.L(key), ignoreEmpty: true, color, bold: false, italic: false, underline: true);
                }
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(MakerNamePatch), e);
            }
        }
    }
}

using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>The mod's own gun maker, Vanta Armory ("needle" guns). The game's makers are a fixed list.</summary>
    internal static class Makers
    {
        public const string VANTA = "gsx_vanta";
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
                if (manufacturer == Makers.VANTA)
                {
                    builder.AddLine(Gsx.L("corpo_name_vanta"), ignoreEmpty: true, RenderHandler.ColorPalette.Yellow, bold: false, italic: false, underline: true);
                }
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(MakerNamePatch), e);
            }
        }
    }
}

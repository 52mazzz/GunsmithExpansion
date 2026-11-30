using System;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>
    /// Print quality raises the value of a gun finished from a printed frame, not only its stats. GunFrameHelper.Finish
    /// creates the gun in a local and multiplies its base stats by the frame's quality (GunHelper.MultiplyBaseStat); no
    /// hook gives that gun. So Finish marks its scope with the frame's quality, and MultiplyBaseStat called inside it adds
    /// an innate value feature to the gun (saved with the item like any ItemFeature, harmless without the mod).
    /// </summary>
    internal static class PrintQuality
    {
        public const string CATEGORY = "gsx_print_quality";
        /// <summary>Value % per quality point, and the quality that counts at most (perfect ingots: +100 -> +50%).</summary>
        public const int POINTS_PER_PERCENT = 2, MAX_QUALITY = 100;

        [ThreadStatic] internal static int? finishing;   // the frame's quality, inside GunFrameHelper.Finish

        internal static void Mark(GameItem gun)
        {
            if (finishing == null || gun == null) return;   // AddItemFeature skips an identifier the gun already has
            int percent = Math.Min(finishing.Value, MAX_QUALITY) / POINTS_PER_PERCENT;
            if (percent == 0) return;
            string label = Gsx.L("print_quality_value", (percent > 0 ? "+" : "") + percent);
            var feature = new ItemFeature(CATEGORY) { identifier = CATEGORY, isFeatureMatch = true };
            feature.SetPublicDisplay(label);
            feature.SetActualDisplay(label);
            feature.SetValueModifier(percent);
            feature.SetPreExposedValueMod(percent);
            gun.AddItemFeature(feature);
        }
    }

    /// <summary>GunFrameHelper.Finish: the frame's print quality, for PrintQuality.Mark; the finalizer always clears it.</summary>
    [HarmonyPatch(typeof(GunFrameHelper), nameof(GunFrameHelper.Finish))]
    internal static class FrameFinishQualityPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(FrameFinishQualityPatch));

        [HarmonyPriority(Priority.First)]
        private static void Prefix(GameItem frame)
        {
            PrintQuality.finishing = frame != null && frame.IsTag("GUN_FRAME_PRINT_QUALITY_INT")
                ? frame.GetTagReadonly("GUN_FRAME_PRINT_QUALITY_INT").GetInt() : (int?)null;
        }

        private static void Finalizer() => PrintQuality.finishing = null;
    }

    /// <summary>GunHelper.MultiplyBaseStat inside GunFrameHelper.Finish: the finished gun gets its value feature.</summary>
    [HarmonyPatch(typeof(GunHelper), nameof(GunHelper.MultiplyBaseStat))]
    internal static class FrameQualityValuePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(FrameQualityValuePatch));

        private static void Postfix(GameItem item)
        {
            try
            {
                PrintQuality.Mark(item);
            }
            catch (Exception e)
            {
                PatchGuard.Fail(nameof(FrameQualityValuePatch), e);
            }
        }
    }
}

namespace GunsmithExpansion
{
    /// <summary>
    /// The game writes a 14 px spacer (RichTextBuilder.AddEmptyLine, no line break) and then the price on the
    /// same line. A worthless item has no price line, so its description lands behind the spacer and looks
    /// indented. For mod items only, OnCreateTooltipEarly adds the missing line break.
    /// </summary>
    internal static class TooltipFix
    {
        public static void Register() => ModHook.OnCreateTooltipEarly += BreakAfterSpacer;

        public static void Unregister() => ModHook.OnCreateTooltipEarly -= BreakAfterSpacer;

        private static void BreakAfterSpacer(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item == null || item.identifier == null) return;
            if (!item.identifier.StartsWith("gsx_", System.StringComparison.Ordinal)) return;
            if (PlayerStore.Instance == null || PlayerStore.Instance.devMode) return;   // dev lines fill that spot
            if (GeneralHelper.IsItemLocked(item)) return;
            if (item.GetCurrentValue(useRetailMarkup: false, withChild: true, includeEvents: true, forceMarkup: false, 0L) != 0L) return;
            builder.NextLine();
        }
    }
}

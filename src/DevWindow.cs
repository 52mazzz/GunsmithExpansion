using System;
using System.Collections.Generic;
using TMPro;

namespace GunsmithExpansion
{
    /// <summary>Dev window built like the game's debug sub-panels (CustomUIDebugPanel): titled columns of buttons, details in tooltips.</summary>
    internal static class DevWindow
    {
        public const string GAME_PANEL = "debug_panel";
        private const float COL = 190f;   // the game's debug panel sizes

        internal struct Button
        {
            public string name, tip;
            public Action action;
            public bool tall;
        }

        public static Button B(string name, Action action, string tip = null, bool tall = false) =>
            new Button { name = name, action = action, tip = tip, tall = tall || name.Length > 24 };

        /// <summary>Hides the game's panel and shows the window (built once, then kept: new buttons appear after a game restart).</summary>
        public static void Open(string id, string title, Func<List<(string title, Button[] buttons)>> columnsOf)
        {
            CustomUIManager ui = CustomUIManager.Instance;
            if (ui == null) return;
            ui.GetWindow(GAME_PANEL)?.Hide();
            CustomUIWindow old = ui.GetWindow(id);
            if (old != null && old.IsAlive) { old.Show(); return; }

            var columns = columnsOf();
            CustomUIBuilder b = ui.CreateWindow(id, title, "rear")
                .SetSize(columns.Count * COL + (columns.Count - 1) * 4f + 16f, 552f)
                .SetDraggable(true)
                .SetCloseOnEscape();
            b.BeginRow();
            foreach (var column in columns)
            {
                b.BeginColumn();
                b.AddLabel("<b>" + column.title + "</b>");
                b.Last?.SetPreferredSize(COL, 20f);
                if (b.Last?.text != null) b.Last.text.alignment = TextAlignmentOptions.Center;
                b.BeginScroll(480f);
                CustomUIDebugPanel.ConfigureColumnScroll(b.CurrentContainer, COL, 2f);
                foreach (Button button in column.buttons)
                {
                    Button captured = button;
                    b.AddButton(button.name, () => Run(title, captured));
                    Style(b.Last, button.tall);
                    if (button.tip != null) b.WithTooltip(button.tip);
                }
                b.End();
                b.End();
            }
            b.End();
            b.Center();
            CustomUIWindow window = b.Show();
            CustomUIDebugPanel.SetBackgroundAlpha(window, 0.8f);
            CustomUIDebugPanel.ForwardDragsToWindow(window);
        }

        public static void Close(string id)
        {
            CustomUIWindow window = CustomUIManager.Instance?.GetWindow(id);
            if (window != null && window.IsAlive) window.Close();
        }

        public static void BackToGamePanel(string id)
        {
            CustomUIManager ui = CustomUIManager.Instance;
            if (ui == null) return;
            ui.GetWindow(id)?.Hide();
            CustomUIWindow panel = ui.GetWindow(GAME_PANEL);
            if (panel != null && panel.IsAlive) panel.Show();
            else CustomUIDebugPanel.Open();
        }

        private static void Style(CustomUIElement element, bool tall)
        {
            if (element == null) return;
            element.SetPreferredSize(COL, tall ? 60f : 30f);
            if (element.text == null) return;
            element.text.alignment = TextAlignmentOptions.Center;
            element.text.enableWordWrapping = tall;
            element.text.fontSizeMax = element.text.fontSize;
            element.text.fontSizeMin = 9f;
            element.text.enableAutoSizing = true;
        }

        private static void Run(string window, Button button)
        {
            try { button.action(); }
            catch (Exception e) { Gsx.Log.Warning("[dev] " + window + ", " + button.name + ": " + e); }
        }
    }
}

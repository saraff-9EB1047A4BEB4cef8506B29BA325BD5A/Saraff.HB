namespace HB.Client.Tree.Theming
{
    public sealed class HbThemePalette
    {
        public bool IsDark { get; }
        public Color WindowBack { get; }
        public Color Surface { get; }
        public Color SurfaceAlt { get; }
        public Color Border { get; }
        public Color TextPrimary { get; }
        public Color TextSecondary { get; }
        public Color DisabledText { get; }
        public Color SelectionBack { get; }
        public Color SelectionText { get; }
        public Color Accent { get; }
        public Color ToolTipBack { get; }
        public Color ToolTipText { get; }

        private HbThemePalette(
            bool isDark,
            Color windowBack,
            Color surface,
            Color surfaceAlt,
            Color border,
            Color textPrimary,
            Color textSecondary,
            Color disabledText,
            Color selectionBack,
            Color selectionText,
            Color accent,
            Color toolTipBack,
            Color toolTipText)
        {
            IsDark = isDark;
            WindowBack = windowBack;
            Surface = surface;
            SurfaceAlt = surfaceAlt;
            Border = border;
            TextPrimary = textPrimary;
            TextSecondary = textSecondary;
            DisabledText = disabledText;
            SelectionBack = selectionBack;
            SelectionText = selectionText;
            Accent = accent;
            ToolTipBack = toolTipBack;
            ToolTipText = toolTipText;
        }

        public static HbThemePalette Light { get; } = new(
            isDark: false,
            windowBack: Color.FromArgb(240, 240, 240),
            surface: Color.White,
            surfaceAlt: Color.FromArgb(243, 243, 243),
            border: Color.FromArgb(208, 208, 208),
            textPrimary: Color.Black,
            textSecondary: Color.FromArgb(64, 64, 64),
            disabledText: Color.FromArgb(160, 160, 160),
            selectionBack: Color.FromArgb(0, 120, 215),
            selectionText: Color.White,
            accent: Color.FromArgb(0, 120, 215),
            toolTipBack: Color.FromArgb(255, 255, 225),
            toolTipText: Color.Black);

        public static HbThemePalette Dark { get; } = new(
            isDark: true,
            windowBack: Color.FromArgb(32, 32, 32),
            surface: Color.FromArgb(50, 50, 50),
            surfaceAlt: Color.FromArgb(45, 45, 48),
            border: Color.FromArgb(63, 63, 70),
            textPrimary: Color.FromArgb(240, 240, 240),
            textSecondary: Color.FromArgb(190, 190, 190),
            disabledText: Color.FromArgb(122, 122, 122),
            selectionBack: Color.FromArgb(40, 100, 180),
            selectionText: Color.White,
            accent: Color.FromArgb(0, 122, 204),
            toolTipBack: Color.FromArgb(45, 45, 48),
            toolTipText: Color.FromArgb(240, 240, 240));
    }
}

using WeifenLuo.WinFormsUI.Docking;

namespace HB.Client.Tree.Theming
{
    public static class HbThemeManager
    {
        public static HbThemePreference Preference { get; private set; } = HbThemePreference.System;

        public static bool IsDark { get; private set; }

        public static HbThemePalette Palette { get; private set; } = HbThemePalette.Light;

        public static void Apply(HbThemePreference preference)
        {
            Preference = Enum.IsDefined(typeof(HbThemePreference), preference)
                ? preference
                : HbThemePreference.System;

            System.Windows.Forms.Application.SetColorMode(Preference switch
            {
                HbThemePreference.Light => SystemColorMode.Classic,
                HbThemePreference.Dark => SystemColorMode.Dark,
                _ => SystemColorMode.System
            });

            IsDark = System.Windows.Forms.Application.IsDarkModeEnabled;
            Palette = IsDark ? HbThemePalette.Dark : HbThemePalette.Light;
        }

        public static ThemeBase CreateDockTheme()
            => IsDark ? new VS2026DarkTheme() : new VS2026LightTheme();
    }
}

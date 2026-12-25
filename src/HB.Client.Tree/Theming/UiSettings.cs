using HB.Localization;

namespace HB.Client.Tree.Theming
{
    public sealed class UiSettings
    {
        public HbThemePreference Theme { get; set; } = HbThemePreference.System;

        public HbLanguage Language { get; set; } = HbLanguage.System;

        public string LastUser { get; set; } = string.Empty;
    }
}

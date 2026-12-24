using System;
using System.Collections.Generic;
using System.Globalization;

namespace HB.Localization
{
    public static class HbLocalization
    {
        public static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");
        public static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");

        public static HbLanguage Resolve(HbLanguage preference, CultureInfo? systemCulture = null)
        {
            if (preference == HbLanguage.Russian || preference == HbLanguage.English)
            {
                return preference;
            }

            var culture = systemCulture ?? CultureInfo.InstalledUICulture;
            return IsEnglish(culture) ? HbLanguage.English : HbLanguage.Russian;
        }

        public static CultureInfo CultureFor(HbLanguage language, CultureInfo? systemCulture = null)
            => Resolve(language, systemCulture) == HbLanguage.English ? EnglishCulture : RussianCulture;

        public static void Apply(HbLanguage language)
        {
            var culture = CultureFor(language);
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public static string TagFor(HbLanguage language, CultureInfo? systemCulture = null)
            => Resolve(language, systemCulture) == HbLanguage.English ? "en" : "ru";

        public static string TagForCurrent()
            => IsEnglish(CultureInfo.CurrentUICulture) ? "en" : "ru";

        public static bool IsEnglish(CultureInfo? culture)
            => culture is not null
                && string.Equals(culture.TwoLetterISOLanguageName, "en", StringComparison.OrdinalIgnoreCase);

        public static string ResolveTag(string? acceptLanguage)
        {
            if (string.IsNullOrWhiteSpace(acceptLanguage))
            {
                return "ru";
            }

            var candidates = new List<(string Tag, double Quality, int Order)>();
            var parts = acceptLanguage!.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i].Trim();
                if (part.Length == 0)
                {
                    continue;
                }

                var segments = part.Split(';');
                var tag = segments[0].Trim();
                var tick = tag.IndexOf('-');
                if (tick >= 0)
                {
                    tag = tag.Substring(0, tick);
                }

                if (!string.Equals(tag, "ru", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(tag, "en", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                double quality = 1.0;
                for (int s = 1; s < segments.Length; s++)
                {
                    var parameter = segments[s].Trim();
                    if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!double.TryParse(parameter.Substring(2).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out quality))
                        {
                            quality = 0.0;
                        }
                    }
                }

                if (quality <= 0.0)
                {
                    continue;
                }

                candidates.Add((tag.ToLowerInvariant(), quality, i));
            }

            if (candidates.Count == 0)
            {
                return "ru";
            }

            candidates.Sort((a, b) =>
            {
                var q = b.Quality.CompareTo(a.Quality);
                return q != 0 ? q : a.Order.CompareTo(b.Order);
            });
            return candidates[0].Tag;
        }

        public static HbLanguage Parse(string? tag)
            => string.Equals(tag?.Trim(), "en", StringComparison.OrdinalIgnoreCase)
                ? HbLanguage.English
                : HbLanguage.Russian;

        public static bool TryParse(string? value, out HbLanguage language)
        {
            switch (value?.Trim().ToLowerInvariant())
            {
                case "system":
                    language = HbLanguage.System;
                    return true;
                case "ru":
                case "ru-ru":
                    language = HbLanguage.Russian;
                    return true;
                case "en":
                case "en-us":
                    language = HbLanguage.English;
                    return true;
                default:
                    language = HbLanguage.System;
                    return false;
            }
        }
    }
}

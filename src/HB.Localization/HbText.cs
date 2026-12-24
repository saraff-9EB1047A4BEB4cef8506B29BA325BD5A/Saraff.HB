using System;
using System.Globalization;
using System.Resources;

namespace HB.Localization
{
    public static class HbText
    {
        private static readonly ResourceManager Resources = new ResourceManager(
            "HB.Localization.Resources.Strings",
            typeof(HbText).Assembly);

        public static string Get(string key)
        {
            if (key is null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            var value = Resources.GetString(key, CultureInfo.CurrentUICulture);
            if (value is null)
            {
                throw new InvalidOperationException("Missing localization resource: " + key);
            }

            return value;
        }

        public static string Format(string key, params object?[] args)
            => string.Format(CultureInfo.CurrentCulture, Get(key), args);
    }
}

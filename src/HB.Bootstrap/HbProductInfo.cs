using System.Reflection;
using HB.Localization;

namespace HB.Bootstrap
{
    public static class HbProductInfo
    {
        public static string Name => HbText.Get(HbKeys.Product.Name);

        public static string VersionShort
        {
            get
            {
                var informational = typeof(HbProductInfo).Assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                    ?.InformationalVersion;

                if (string.IsNullOrWhiteSpace(informational))
                {
                    return "3.0";
                }

                var plusIndex = informational.IndexOf('+');
                if (plusIndex >= 0)
                {
                    informational = informational[..plusIndex];
                }

                var parts = informational.Split('.');
                if (parts.Length < 2 || !int.TryParse(parts[0], out _) || !int.TryParse(parts[1], out _))
                {
                    return "3.0";
                }

                return parts[0] + "." + parts[1];
            }
        }

        public static string MainTitle => HbText.Format(HbKeys.Product.MainTitle, Name, VersionShort);

        public static string LoginTitle => HbText.Format(HbKeys.Product.LoginTitle, Name, VersionShort);

        public static string TreeTitle => HbText.Format(HbKeys.Product.TreeTitle, Name, VersionShort);
    }
}

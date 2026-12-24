using System.Globalization;
using System.Runtime.CompilerServices;

namespace HB.Server.Tests
{
    internal static class TestDefaults
    {
        [ModuleInitializer]
        internal static void Initialize()
        {
            var ru = CultureInfo.GetCultureInfo("ru-RU");
            CultureInfo.DefaultThreadCurrentCulture = ru;
            CultureInfo.DefaultThreadCurrentUICulture = ru;
            CultureInfo.CurrentCulture = ru;
            CultureInfo.CurrentUICulture = ru;
        }
    }
}

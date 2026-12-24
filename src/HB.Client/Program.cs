using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.Theming;
using HB.Contracts;
using HB.Infrastructure.Remote;
using HB.Localization;

namespace HB.Client
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            var master = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";
            var systemDb = "HB_Primary_System";
            var tenantDb = "HB_Primary_Work";
            var tablespaceName = "primary";
            var dataDir = @"C:\Users\saraff\AppData\Local\Temp\kilo\hb-client";
            var user = "ADMIN";
            var password = "admin123";
            var transport = "inproc";
            var serverUrl = "http://localhost:5000";
            string? langArg = null;

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--master": master = args[++i]; break;
                    case "--system-db": systemDb = args[++i]; break;
                    case "--tenant-db": tenantDb = args[++i]; break;
                    case "--tablespace": tablespaceName = args[++i]; break;
                    case "--data-dir": dataDir = args[++i]; break;
                    case "--transport": transport = args[++i]; break;
                    case "--server": serverUrl = args[++i]; break;
                    case "--lang": langArg = args[++i]; break;
                }
            }

            var settingsService = new UiSettingsService();
            var languageOverridden = HbLocalization.TryParse(langArg, out var overrideLanguage);
            var languagePreference = languageOverridden ? overrideLanguage : settingsService.Load().Language;
            HbLocalization.Apply(languagePreference);

            var systemCs = "Server=(localdb)\\MSSQLLocalDB;Database=" + systemDb + ";Integrated Security=true;TrustServerCertificate=true";
            var tenantCs = "Server=(localdb)\\MSSQLLocalDB;Database=" + tenantDb + ";Integrated Security=true;TrustServerCertificate=true";

            bool seed = args.Contains("--demo") || args.Contains("--selftest");
            if (seed)
            {
                DemoSeeder.Seed(master, systemDb, systemCs, tenantDb, tenantCs, tablespaceName, dataDir);
            }

            using var factory = CreateFactory(transport, serverUrl, systemCs);

            if (args.Contains("--selftest"))
            {
                using var session = factory.Open(user, password, tablespaceName);
                var accounts = session.GetService<IAccountsService>();
                int count = accounts.GetAccountsAsync().GetAwaiter().GetResult().Count;
                Console.WriteLine("SELFTEST OK: accounts=" + count + " (transport=" + transport + ")");
                return;
            }

            ApplicationConfiguration.Initialize();
            using var login = new LoginForm(factory, user, tablespaceName);
            if (login.ShowDialog() == DialogResult.OK && login.Session is not null)
            {
                System.Windows.Forms.Application.Run(new MainForm(
                    login.Session,
                    languageOverridden ? null : settingsService,
                    languagePreference));
            }
        }

        private static IHbSessionFactory CreateFactory(string transport, string serverUrl, string systemCs)
        {
            return string.Equals(transport, "http", StringComparison.OrdinalIgnoreCase)
                ? new HbRemoteSessionFactory(serverUrl)
                : HbBootstrap.CreateSessionFactory(systemCs);
        }
    }
}

using System.ComponentModel;
using System.Text.Json;
using HB.Application;
using HB.Contracts;

namespace HB.Infrastructure.Currency
{
    public sealed class CurrencySettingsService : Component, ICurrencySettingsService
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SARAFF", "HB 3.0", "currency-settings.json");

        private static readonly string LegacyFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SARAFF", "HB 2.0", "currency-settings.json");

        public CurrencySettings Load()
        {
            try
            {
                var path = File.Exists(FilePath)
                    ? FilePath
                    : File.Exists(LegacyFilePath) ? LegacyFilePath : null;

                if (path is not null)
                {
                    var json = File.ReadAllText(path);
                    return JsonSerializer.Deserialize<CurrencySettings>(json, Json) ?? new CurrencySettings();
                }
            }
            catch
            {
            }

            return new CurrencySettings();
        }

        public void Save(CurrencySettings settings)
        {
            try
            {
                var dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Json));
            }
            catch
            {
            }
        }
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using HB.Localization;

namespace HB.Client.Tree.Theming
{
    public sealed class UiSettingsService
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public static string DefaultFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SARAFF", "HB 3.0", "ui-settings.json");

        public string FilePath { get; }

        public UiSettingsService() : this(DefaultFilePath)
        {
        }

        public UiSettingsService(string filePath)
        {
            FilePath = filePath;
        }

        public UiSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    using var document = JsonDocument.Parse(json);
                    if (document.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        var settings = new UiSettings();
                        if (TryGetProperty(document.RootElement, "theme", out var theme))
                        {
                            settings.Theme = ParseEnum(theme, HbThemePreference.System);
                        }

                        if (TryGetProperty(document.RootElement, "language", out var language))
                        {
                            settings.Language = ParseEnum(language, HbLanguage.System);
                        }

                        if (TryGetProperty(document.RootElement, "lastUser", out var lastUser)
                            && lastUser.ValueKind == JsonValueKind.String)
                        {
                            settings.LastUser = lastUser.GetString()?.Trim() ?? string.Empty;
                        }

                        return settings;
                    }
                }
            }
            catch
            {
            }

            return new UiSettings();
        }

        private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }

            value = default;
            return false;
        }

        private static T ParseEnum<T>(JsonElement element, T fallback) where T : struct, Enum
        {
            T parsed;
            if (element.ValueKind == JsonValueKind.String)
            {
                if (!Enum.TryParse(element.GetString(), ignoreCase: true, out parsed))
                {
                    return fallback;
                }
            }
            else if (element.ValueKind == JsonValueKind.Number)
            {
                if (!element.TryGetInt32(out var number))
                {
                    return fallback;
                }

                parsed = (T)Enum.ToObject(typeof(T), number);
            }
            else
            {
                return fallback;
            }

            return Enum.IsDefined(typeof(T), parsed) ? parsed : fallback;
        }

        public void Update(Action<UiSettings> update)
        {
            var settings = Load();
            update(settings);
            Save(settings);
        }

        public void Save(UiSettings settings)
        {
            try
            {
                var theme = Enum.IsDefined(typeof(HbThemePreference), settings.Theme)
                    ? settings.Theme
                    : HbThemePreference.System;
                var language = Enum.IsDefined(typeof(HbLanguage), settings.Language)
                    ? settings.Language
                    : HbLanguage.System;
                var lastUser = settings.LastUser?.Trim() ?? string.Empty;
                var dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(FilePath, JsonSerializer.Serialize(new UiSettings { Theme = theme, Language = language, LastUser = lastUser }, Json));
            }
            catch
            {
            }
        }
    }
}

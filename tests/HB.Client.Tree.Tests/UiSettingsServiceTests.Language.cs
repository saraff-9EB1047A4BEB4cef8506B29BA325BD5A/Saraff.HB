using HB.Client.Tree.Theming;
using HB.Localization;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed partial class UiSettingsServiceTests
    {
        [Theory]
        [InlineData(HbLanguage.System)]
        [InlineData(HbLanguage.Russian)]
        [InlineData(HbLanguage.English)]
        public void SaveAndLoad_RoundTripsLanguage(HbLanguage language)
        {
            var dir = Path.Combine(Path.GetTempPath(), "hb-ui-language-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(dir, "ui-settings.json");
            try
            {
                var service = new UiSettingsService(path);
                service.Save(new UiSettings { Theme = HbThemePreference.Dark, Language = language });

                var loaded = new UiSettingsService(path).Load();
                Assert.Equal(HbThemePreference.Dark, loaded.Theme);
                Assert.Equal(language, loaded.Language);
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
        }

        [Fact]
        public void Load_OldFileWithoutLanguage_DefaultsToSystemAndKeepsTheme()
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-old-settings-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, "{\"theme\":\"Light\"}");
                var loaded = new UiSettingsService(path).Load();
                Assert.Equal(HbThemePreference.Light, loaded.Theme);
                Assert.Equal(HbLanguage.System, loaded.Language);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Theory]
        [InlineData("{\"theme\":\"Dark\",\"language\":\"Unknown\"}")]
        [InlineData("{\"theme\":\"Dark\",\"language\":999}")]
        public void Load_InvalidLanguage_FallsBackToSystemAndKeepsTheme(string json)
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-invalid-language-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, json);
                var loaded = new UiSettingsService(path).Load();
                Assert.Equal(HbThemePreference.Dark, loaded.Theme);
                Assert.Equal(HbLanguage.System, loaded.Language);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void Save_InvalidLanguage_WritesSystemAndKeepsTheme()
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-invalid-language-save-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var service = new UiSettingsService(path);
                service.Save(new UiSettings { Theme = HbThemePreference.Light, Language = (HbLanguage)999 });

                var loaded = service.Load();
                Assert.Equal(HbThemePreference.Light, loaded.Theme);
                Assert.Equal(HbLanguage.System, loaded.Language);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}

using HB.Client.Tree.Theming;
using HB.Localization;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed partial class UiSettingsServiceTests
    {
        [Theory]
        [InlineData("admin")]
        [InlineData("user_1")]
        [InlineData("  Ivan  ", "Ivan")]
        public void SaveAndLoad_RoundTripsLastUser(string saved, string? expected = null)
        {
            var dir = Path.Combine(Path.GetTempPath(), "hb-ui-user-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(dir, "ui-settings.json");
            try
            {
                var service = new UiSettingsService(path);
                service.Save(new UiSettings { Theme = HbThemePreference.Dark, Language = HbLanguage.English, LastUser = saved });

                var loaded = new UiSettingsService(path).Load();
                Assert.Equal(expected ?? saved, loaded.LastUser);
                Assert.Equal(HbThemePreference.Dark, loaded.Theme);
                Assert.Equal(HbLanguage.English, loaded.Language);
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
        public void Load_OldFileWithoutLastUser_DefaultsToEmptyAndKeepsOtherSettings()
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-old-user-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, "{\"theme\":\"Light\",\"language\":\"English\"}");
                var loaded = new UiSettingsService(path).Load();
                Assert.Equal(HbThemePreference.Light, loaded.Theme);
                Assert.Equal(HbLanguage.English, loaded.Language);
                Assert.Equal(string.Empty, loaded.LastUser);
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
        [InlineData("{\"theme\":\"Dark\",\"lastUser\":123}")]
        [InlineData("{\"theme\":\"Dark\",\"lastUser\":null}")]
        [InlineData("{\"theme\":\"Dark\",\"lastUser\":\"   \"}")]
        [InlineData("{\"theme\":\"Dark\",\"lastUser\":[]}")]
        public void Load_InvalidLastUser_FallsBackToEmptyAndKeepsTheme(string json)
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-invalid-user-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, json);
                var loaded = new UiSettingsService(path).Load();
                Assert.Equal(HbThemePreference.Dark, loaded.Theme);
                Assert.Equal(string.Empty, loaded.LastUser);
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
        public void Load_LastUserPropertyName_IsCaseInsensitive()
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-case-user-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, "{\"LastUser\":\"  OtherUser  \"}");
                Assert.Equal("OtherUser", new UiSettingsService(path).Load().LastUser);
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
        public void Update_LastUser_KeepsThemeAndLanguage()
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-update-user-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var service = new UiSettingsService(path);
                service.Save(new UiSettings { Theme = HbThemePreference.Light, Language = HbLanguage.Russian });
                service.Update(settings => settings.LastUser = "accountant");

                var loaded = service.Load();
                Assert.Equal("accountant", loaded.LastUser);
                Assert.Equal(HbThemePreference.Light, loaded.Theme);
                Assert.Equal(HbLanguage.Russian, loaded.Language);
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
        public void Update_Theme_KeepsLastUserAndLanguage()
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-update-theme-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var service = new UiSettingsService(path);
                service.Save(new UiSettings { Theme = HbThemePreference.Light, Language = HbLanguage.English, LastUser = "accountant" });
                service.Update(settings => settings.Theme = HbThemePreference.Dark);

                var loaded = service.Load();
                Assert.Equal("accountant", loaded.LastUser);
                Assert.Equal(HbThemePreference.Dark, loaded.Theme);
                Assert.Equal(HbLanguage.English, loaded.Language);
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

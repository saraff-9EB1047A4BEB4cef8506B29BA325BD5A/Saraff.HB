using HB.Client.Tree.Theming;
using HB.Localization;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed partial class UiSettingsServiceTests
    {
        [Theory]
        [InlineData(HbThemePreference.System)]
        [InlineData(HbThemePreference.Light)]
        [InlineData(HbThemePreference.Dark)]
        public void SaveAndLoad_RoundTripsTheme(HbThemePreference theme)
        {
            var dir = Path.Combine(Path.GetTempPath(), "hb-ui-settings-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(dir, "nested", "ui-settings.json");
            try
            {
                var service = new UiSettingsService(path);
                service.Save(new UiSettings { Theme = theme });

                Assert.True(File.Exists(path));
                Assert.Equal(theme, service.Load().Theme);
                Assert.Equal(theme, new UiSettingsService(path).Load().Theme);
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
        public void Load_MissingFile_ReturnsSystem()
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-missing-" + Guid.NewGuid().ToString("N"), "ui-settings.json");

            Assert.Equal(HbThemePreference.System, new UiSettingsService(path).Load().Theme);
        }

        [Theory]
        [InlineData("{broken")]
        [InlineData("")]
        [InlineData("{}")]
        [InlineData("{\"theme\":\"Unknown\"}")]
        [InlineData("{\"theme\":999}")]
        public void Load_InvalidContent_FallsBackToSystem(string json)
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-invalid-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, json);

                Assert.Equal(HbThemePreference.System, new UiSettingsService(path).Load().Theme);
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
        public void Save_InvalidTheme_WritesSystem()
        {
            var path = Path.Combine(Path.GetTempPath(), "hb-invalid-save-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var service = new UiSettingsService(path);
                service.Save(new UiSettings { Theme = (HbThemePreference)999 });

                Assert.Equal(HbThemePreference.System, service.Load().Theme);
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

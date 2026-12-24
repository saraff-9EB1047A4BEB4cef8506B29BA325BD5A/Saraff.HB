using System.Globalization;
using Xunit;

namespace HB.Localization.Tests
{
    public sealed class HbLocalizationTests
    {
        [Theory]
        [InlineData(HbLanguage.System, "ru-RU", HbLanguage.Russian)]
        [InlineData(HbLanguage.System, "ru-BY", HbLanguage.Russian)]
        [InlineData(HbLanguage.System, "en-US", HbLanguage.English)]
        [InlineData(HbLanguage.System, "en-GB", HbLanguage.English)]
        [InlineData(HbLanguage.System, "de-DE", HbLanguage.Russian)]
        [InlineData(HbLanguage.System, "uk-UA", HbLanguage.Russian)]
        [InlineData(HbLanguage.Russian, "en-US", HbLanguage.Russian)]
        [InlineData(HbLanguage.English, "ru-RU", HbLanguage.English)]
        public void Resolve_UsesExplicitPreferenceOrSystemLanguage(HbLanguage preference, string systemCulture, HbLanguage expected)
        {
            Assert.Equal(expected, HbLocalization.Resolve(preference, CultureInfo.GetCultureInfo(systemCulture)));
        }

        [Theory]
        [InlineData(HbLanguage.System, "ru-RU", "ru-RU")]
        [InlineData(HbLanguage.System, "en-US", "en-US")]
        [InlineData(HbLanguage.System, "en-GB", "en-US")]
        [InlineData(HbLanguage.System, "de-DE", "ru-RU")]
        [InlineData(HbLanguage.English, "ru-RU", "en-US")]
        [InlineData(HbLanguage.Russian, "en-US", "ru-RU")]
        public void CultureFor_ReturnsSupportedCulture(HbLanguage preference, string systemCulture, string expected)
        {
            Assert.Equal(expected, HbLocalization.CultureFor(preference, CultureInfo.GetCultureInfo(systemCulture)).Name);
        }

        [Theory]
        [InlineData(null, "ru")]
        [InlineData("", "ru")]
        [InlineData("   ", "ru")]
        [InlineData("ru", "ru")]
        [InlineData("ru-RU", "ru")]
        [InlineData("en", "en")]
        [InlineData("en-US", "en")]
        [InlineData("en-GB,en;q=0.9", "en")]
        [InlineData("en-US,en;q=0.9,ru;q=0.8", "en")]
        [InlineData("ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7", "ru")]
        [InlineData("ru;q=0.5,en;q=0.9", "en")]
        [InlineData("fr-FR,en;q=0.8", "en")]
        [InlineData("fr-FR,de-DE", "ru")]
        [InlineData("en;q=0,ru;q=0.8", "ru")]
        [InlineData("en;q=abc,ru;q=0.5", "ru")]
        [InlineData("*,en;q=0.5", "en")]
        [InlineData(" EN-us ", "en")]
        public void ResolveTag_SelectsSupportedLanguage(string? header, string expected)
        {
            Assert.Equal(expected, HbLocalization.ResolveTag(header));
        }

        [Theory]
        [InlineData("system", true, HbLanguage.System)]
        [InlineData("SYSTEM", true, HbLanguage.System)]
        [InlineData("ru", true, HbLanguage.Russian)]
        [InlineData("ru-RU", true, HbLanguage.Russian)]
        [InlineData("en", true, HbLanguage.English)]
        [InlineData("en-US", true, HbLanguage.English)]
        [InlineData("de", false, HbLanguage.System)]
        [InlineData("", false, HbLanguage.System)]
        [InlineData(null, false, HbLanguage.System)]
        public void TryParse_HandlesCliValues(string? value, bool ok, HbLanguage expected)
        {
            Assert.Equal(ok, HbLocalization.TryParse(value, out var language));
            Assert.Equal(expected, language);
        }

        [Fact]
        public void Apply_ChangesOnlyCurrentUICulture()
        {
            var savedUi = CultureInfo.CurrentUICulture;
            var savedDefaultUi = CultureInfo.DefaultThreadCurrentUICulture;
            var savedCulture = CultureInfo.CurrentCulture;
            var savedDefaultCulture = CultureInfo.DefaultThreadCurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");

                HbLocalization.Apply(HbLanguage.English);

                Assert.Equal("en-US", CultureInfo.CurrentUICulture.Name);
                Assert.Equal("en-US", CultureInfo.DefaultThreadCurrentUICulture!.Name);
                Assert.Equal("ru-RU", CultureInfo.CurrentCulture.Name);
                Assert.Equal(savedDefaultCulture?.Name, CultureInfo.DefaultThreadCurrentCulture?.Name);
            }
            finally
            {
                CultureInfo.CurrentUICulture = savedUi;
                CultureInfo.DefaultThreadCurrentUICulture = savedDefaultUi;
                CultureInfo.CurrentCulture = savedCulture;
                CultureInfo.DefaultThreadCurrentCulture = savedDefaultCulture;
            }
        }

        [Theory]
        [InlineData("en-US", "en-US", "en")]
        [InlineData("en", "ru-RU", "en")]
        [InlineData("ru-RU", "en-US", "ru")]
        [InlineData("de-DE", "ru-RU", "ru")]
        public void TagForCurrent_FollowsCurrentUICulture(string ui, string formatting, string expectedTag)
        {
            var savedUi = CultureInfo.CurrentUICulture;
            var savedCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(ui);
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(formatting);
                Assert.Equal(expectedTag, HbLocalization.TagForCurrent());
            }
            finally
            {
                CultureInfo.CurrentUICulture = savedUi;
                CultureInfo.CurrentCulture = savedCulture;
            }
        }
    }
}

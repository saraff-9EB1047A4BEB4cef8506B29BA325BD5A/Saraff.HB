using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using Xunit;

namespace HB.Localization.Tests
{
    public sealed class LocalizationResourcesTests
    {
        private static readonly ResourceManager Resources = new(
            "HB.Localization.Resources.Strings",
            typeof(HbText).Assembly);

        private static IReadOnlyList<string> AllKeys()
        {
            var keys = new List<string>();
            Collect(typeof(HbKeys), keys);
            return keys;
        }

        private static void Collect(Type type, List<string> keys)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                Assert.True(field.IsLiteral, field.Name + " must be a const");
                Assert.Equal(typeof(string), field.FieldType);
                keys.Add((string)field.GetRawConstantValue()!);
            }

            foreach (var nested in type.GetNestedTypes(BindingFlags.Public))
            {
                Collect(nested, keys);
            }
        }

        [Fact]
        public void KeysAreUnique()
        {
            var keys = AllKeys();
            Assert.NotEmpty(keys);
            Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        }

        [Fact]
        public void BothLanguagesContainAllKeysWithNonEmptyValues()
        {
            var expected = AllKeys().ToHashSet(StringComparer.Ordinal);
            var ru = Resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
            var en = Resources.GetResourceSet(CultureInfo.GetCultureInfo("en"), createIfNotExists: true, tryParents: false);
            Assert.NotNull(ru);
            Assert.NotNull(en);

            Assert.Equal(expected, ru!.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key).ToHashSet(StringComparer.Ordinal));
            Assert.Equal(expected, en!.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key).ToHashSet(StringComparer.Ordinal));

            foreach (var key in expected)
            {
                var ruValue = Resources.GetString(key, HbLocalization.RussianCulture);
                var enValue = Resources.GetString(key, HbLocalization.EnglishCulture);
                Assert.False(string.IsNullOrWhiteSpace(ruValue), "ru value is empty: " + key);
                Assert.False(string.IsNullOrWhiteSpace(enValue), "en value is empty: " + key);
            }
        }

        [Fact]
        public void EnglishSatelliteIsLoadedInsteadOfNeutralRussian()
        {
            Assert.NotEqual(
                Resources.GetString(HbKeys.Common.Cancel, HbLocalization.RussianCulture),
                Resources.GetString(HbKeys.Common.Cancel, HbLocalization.EnglishCulture));
            Assert.NotEqual(
                Resources.GetString(HbKeys.Product.Name, HbLocalization.RussianCulture),
                Resources.GetString(HbKeys.Product.Name, HbLocalization.EnglishCulture));
        }

        [Fact]
        public void PlaceholdersMatchBetweenLanguages()
        {
            var pattern = new Regex(@"\{(\d+)[^}]*\}", RegexOptions.CultureInvariant);
            foreach (var key in AllKeys())
            {
                var ru = pattern.Matches(Resources.GetString(key, HbLocalization.RussianCulture)!)
                    .Select(m => m.Groups[1].Value).OrderBy(x => x).ToArray();
                var en = pattern.Matches(Resources.GetString(key, HbLocalization.EnglishCulture)!)
                    .Select(m => m.Groups[1].Value).OrderBy(x => x).ToArray();
                Assert.Equal(ru, en);
            }
        }

        [Fact]
        public void GetThrowsForMissingKey()
        {
            Assert.Throws<InvalidOperationException>(() => HbText.Get("Missing.Key.For.Test"));
        }

        [Fact]
        public void GetAndFormatUseCurrentUICulture()
        {
            var savedUi = CultureInfo.CurrentUICulture;
            var savedCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentUICulture = HbLocalization.EnglishCulture;
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                Assert.Equal("HomeBuh", HbText.Get(HbKeys.Product.Name));
                var title = HbText.Format(HbKeys.Product.TreeTitle, HbText.Get(HbKeys.Product.Name), "3.0");
                Assert.Equal("HomeBuh 3.0 — tree", title);
            }
            finally
            {
                CultureInfo.CurrentUICulture = savedUi;
                CultureInfo.CurrentCulture = savedCulture;
            }
        }
    }
}

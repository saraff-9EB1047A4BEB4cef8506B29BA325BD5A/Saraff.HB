using System.Globalization;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class AmountExpressionTests
    {
        [Fact]
        public void EvaluateAmount_ComputesSimpleExpressions()
        {
            using var scope = new CultureScope("ru-RU");
            AssertAmount("123*2", 246m);
            AssertAmount("12+56-5", 63m);
            AssertAmount("(10+5)*2", 30m);
            AssertAmount("100/4", 25m);
            AssertAmount("10/3", 3.3333m);
            AssertAmount("1,5*2", 3m);
            AssertAmount("1.5*2", 3m);
            AssertAmount(" 12 + 3 * 4 ", 24m);
            AssertAmount("10-12+5", 3m);
            AssertAmount("+5+5", 10m);
            AssertAmount("100/(2+3)", 20m);
        }

        [Fact]
        public void EvaluateAmount_FollowsCultureForDecimalSeparator()
        {
            using (new CultureScope("ru-RU"))
            {
                AssertAmount("1,5+1,5", 3m);
                AssertAmount("1.5+1.5", 3m);
            }

            using (new CultureScope("en-US"))
            {
                AssertAmount("1.5+1.5", 3m);
                AssertAmount("1,5+1,5", 3m);
            }
        }

        [Fact]
        public void EvaluateAmount_RejectsInvalidExpressions()
        {
            using var scope = new CultureScope("ru-RU");
            var invalid = new[]
            {
                null,
                "",
                "   ",
                "abc",
                "1/0",
                "1/(2-2)",
                "1+",
                "12+",
                "*2",
                "12+abc",
                "(1+2",
                "1+2)",
                "1..2",
                "1,2,3",
                "-5",
                "0",
                "5-5",
                "12.34567",
                "999999999999999999999999*999999999999999999999999",
                new string('(', 40) + "1" + new string(')', 40),
                new string('1', 257)
            };

            foreach (var text in invalid)
            {
                Assert.False(HbNumber.TryEvaluateAmount(text, out var amount), $"Expression should be invalid: [{text}]");
                Assert.Equal(0m, amount);
            }
        }

        [Fact]
        public void ParseAmount_RemainsStrictNumberParsing()
        {
            using var scope = new CultureScope("ru-RU");
            Assert.False(HbNumber.TryParseAmount("123*2", out _));
            Assert.True(HbNumber.TryParseAmount("12,5", out var comma));
            Assert.Equal(12.5m, comma);
            Assert.True(HbNumber.TryEvaluateAmount("12,5", out var plain));
            Assert.Equal(12.5m, plain);
            Assert.False(HbNumber.TryEvaluateAmount("12.34567", out _));
        }

        [Fact]
        public void Normalize_ReplacesOnlyEvaluatedExpressions()
        {
            using var scope = new CultureScope("ru-RU");
            Assert.False(HbAmountInput.TryNormalize("12,5", out _));
            Assert.False(HbAmountInput.TryNormalize("12.34567", out _));
            Assert.False(HbAmountInput.TryNormalize("1/0", out _));
            Assert.False(HbAmountInput.TryNormalize("1+", out _));

            Assert.True(HbAmountInput.TryNormalize("123*2", out var formatted));
            Assert.Equal(HbNumber.FormatAmount(246m), formatted);
            Assert.True(HbAmountInput.TryNormalize("12.34567*1", out var rounded));
            Assert.Equal(HbNumber.FormatAmount(12.3457m), rounded);
        }

        private static void AssertAmount(string text, decimal expected)
        {
            Assert.True(HbNumber.TryEvaluateAmount(text, out var amount), $"Expression should be valid: [{text}]");
            Assert.Equal(expected, amount);
        }

        private sealed class CultureScope : IDisposable
        {
            private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

            public CultureScope(string culture)
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            }

            public void Dispose()
            {
                CultureInfo.CurrentCulture = _culture;
            }
        }
    }
}

using System.Globalization;

namespace HB.Client.Tree
{
    internal static class HbNumber
    {
        private const decimal MaxAmount = 100_000_000_000_000m;

        internal static bool TryParseAmount(string? text, out decimal amount)
        {
            amount = 0m;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            var trimmed = text.Trim();
            const NumberStyles styles = NumberStyles.AllowDecimalPoint
                | NumberStyles.AllowLeadingWhite
                | NumberStyles.AllowTrailingWhite;

            if (!decimal.TryParse(trimmed, styles, CultureInfo.CurrentCulture, out amount)
                && !decimal.TryParse(trimmed.Replace(',', '.'), styles, CultureInfo.InvariantCulture, out amount))
            {
                return false;
            }

            return IsValidAmount(amount);
        }

        internal static bool TryEvaluateAmount(string? text, out decimal amount)
        {
            amount = 0m;
            if (TryParseAmount(text, out amount))
            {
                return true;
            }

            if (!HbAmountExpression.TryEvaluate(text, out var raw, out var hasOperation) || !hasOperation)
            {
                amount = 0m;
                return false;
            }

            var rounded = decimal.Round(raw, 4, MidpointRounding.AwayFromZero);
            if (!IsValidAmount(rounded))
            {
                amount = 0m;
                return false;
            }

            amount = rounded;
            return true;
        }

        internal static decimal ParseAmountOrZero(string? text)
            => TryParseAmount(text, out var amount) ? amount : 0m;

        private static bool IsValidAmount(decimal amount)
            => amount > 0m && amount < MaxAmount && decimal.Round(amount, 4) == amount;

        internal static string FormatAmount(decimal amount)
            => amount.ToString("0.####", CultureInfo.CurrentCulture);
    }
}

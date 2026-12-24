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

            return amount > 0m && amount < MaxAmount && decimal.Round(amount, 4) == amount;
        }

        internal static decimal ParseAmountOrZero(string? text)
            => TryParseAmount(text, out var amount) ? amount : 0m;

        internal static string FormatAmount(decimal amount)
            => amount.ToString("0.####", CultureInfo.CurrentCulture);
    }
}

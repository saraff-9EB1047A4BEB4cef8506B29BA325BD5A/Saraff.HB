using System.Windows.Forms;

namespace HB.Client.Tree
{
    internal static class HbAmountInput
    {
        internal static bool TryNormalize(string? text, out string formatted)
        {
            formatted = string.Empty;
            if (HbNumber.TryParseAmount(text, out _))
            {
                return false;
            }

            if (!HbNumber.TryEvaluateAmount(text, out var amount))
            {
                return false;
            }

            formatted = HbNumber.FormatAmount(amount);
            return true;
        }

        internal static void Attach(TextBox box)
        {
            box.Leave += (_, _) => Normalize(box);
        }

        internal static void Normalize(TextBox box)
        {
            if (!TryNormalize(box.Text, out var formatted))
            {
                return;
            }

            box.Text = formatted;
            box.SelectionStart = box.Text.Length;
        }
    }
}

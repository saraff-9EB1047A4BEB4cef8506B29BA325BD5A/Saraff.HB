using HB.Localization;

namespace HB.Client.Tree;

public sealed class HbPeriodDialog : Form
{
    public HbPeriod SelectedPeriod { get; private set; }

    public HbPeriodDialog(HbPeriod current, bool custom = false)
    {
        SelectedPeriod = current;
        Text = HbText.Get(HbKeys.Tree.PeriodDialog.Title);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ClientSize = new Size(312, 152);
        var choices = new ComboBox { Left = 12, Top = 12, Width = 288, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = HbText.Get(HbKeys.Tree.PeriodDialog.Period) };
        var kinds = Enum.GetValues<HbPeriod.Kind>();
        foreach (var kind in kinds)
            choices.Items.Add(kind == HbPeriod.Kind.Custom ? HbText.Get(HbKeys.Tree.Period.Custom) : new HbPeriod { PeriodKind = kind }.ToString());

        var dates = current.Resolve();
        var from = new DateTimePicker { Left = 12, Top = 68, Width = 136, Format = DateTimePickerFormat.Short, Value = dates.From, AccessibleName = HbText.Get(HbKeys.Tree.PeriodDialog.From) };
        var to = new DateTimePicker { Left = 164, Top = 68, Width = 136, Format = DateTimePickerFormat.Short, Value = dates.To, AccessibleName = HbText.Get(HbKeys.Tree.PeriodDialog.To) };
        choices.SelectedIndexChanged += (_, _) =>
        {
            var kind = kinds[choices.SelectedIndex];
            from.Enabled = to.Enabled = kind == HbPeriod.Kind.Custom;
            if (kind != HbPeriod.Kind.Custom)
                (from.Value, to.Value) = new HbPeriod { PeriodKind = kind }.Resolve();
        };
        choices.SelectedIndex = Array.IndexOf(kinds, custom ? HbPeriod.Kind.Custom : current.PeriodKind);
        var apply = new Button { Text = HbText.Get(HbKeys.Tree.PeriodDialog.Apply), Left = 100, Top = 115, Width = 100, AutoSize = true };
        var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), Left = 210, Top = 115, Width = 90, AutoSize = true, DialogResult = DialogResult.Cancel };
        apply.Click += (_, _) =>
        {
            if (from.Value.Date > to.Value.Date)
            {
                MessageBox.Show(this, HbText.Get(HbKeys.Tree.PeriodDialog.StartAfterEnd), Text);
                from.Focus();
                return;
            }
            SelectedPeriod = new HbPeriod { PeriodKind = kinds[choices.SelectedIndex], From = from.Value.Date, To = to.Value.Date };
            DialogResult = DialogResult.OK;
        };
        Controls.AddRange(new Control[] { choices, new Label { Text = HbText.Get(HbKeys.Tree.PeriodDialog.From), Left = 12, Top = 47 }, new Label { Text = HbText.Get(HbKeys.Tree.PeriodDialog.To), Left = 164, Top = 47 }, from, to, apply, cancel });
        AcceptButton = apply;
        CancelButton = cancel;
    }
}

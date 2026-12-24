using System.Globalization;
using System.Runtime.InteropServices;
using HB.Contracts;
using HB.Client.Tree.Commands;

using HB.Localization;

namespace HB.Client.Tree;

internal static class OlapExcel
{
    internal static void Open(IHbOlapReport report)
    {
        var type = Type.GetTypeFromProgID("Excel.Application") ?? throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Olap.ExcelRequired));
        var data = report.GetExportData();
        if (data.Rows.Count == 0)
        {
            MessageBox.Show(HbText.Get(HbKeys.Tree.Olap.NoData), report.DimensionName);
            return;
        }
        var references = new Stack<object>();
        dynamic Track(object value) { references.Push(value); return value; }
        dynamic app = Track(Activator.CreateInstance(type)!);
        bool visible = false;
        try
        {
            dynamic books = Track(app.Workbooks);
            dynamic book = Track(books.Add());
            PopulateWorkbook((object)book, report, data, Track);
            app.Visible = true;
            visible = true;
        }
        finally
        {
            try { if (!visible) { app.DisplayAlerts = false; app.Quit(); } }
            finally { while (references.TryPop(out var obj)) Marshal.ReleaseComObject(obj); }
        }
    }

    internal static void ValidateSheetSize(int rows)
    {
        if (rows > 1_048_575) throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Olap.SheetLimit));
    }

    internal static (HashSet<int> Year, HashSet<int> Quarter) FindClosingRows(OlapExportDto data)
    {
        var year = new Dictionary<(string Year, string Currency, string Deposit), int>();
        var quarter = new Dictionary<(string Year, string Quarter, string Currency, string Deposit), int>();
        for (int i = 0; i < data.Rows.Count; i++)
        {
            var row = data.Rows[i];
            var key = (row.RowHeaders[0], row.ColumnHeaders[0], row.ColumnHeaders[1]);
            var quarterKey = (key.Item1, row.RowHeaders[1], key.Item2, key.Item3);
            int month = Month(i);
            if (!year.TryGetValue(key, out int y) || Month(y) < month) year[key] = i;
            if (!quarter.TryGetValue(quarterKey, out int q) || Month(q) < month) quarter[quarterKey] = i;
        }
        return (year.Values.ToHashSet(), quarter.Values.ToHashSet());

        int Month(int index) => int.Parse(data.Rows[index].RowHeaders[2], CultureInfo.InvariantCulture);
    }

    internal static OlapExportDto BuildDepositSource(OlapExportDto data)
    {
        // A regular PivotTable cannot roll up snapshots. Make each grain a separate filter item.
        var (years, quarters) = FindClosingRows(data);
        ValidateSheetSize(data.Rows.Count + years.Count + quarters.Count);
        var source = new OlapExportDto
        {
            RowFields = [HbText.Get(HbKeys.Tree.PeriodDialog.Period)],
            ColumnFields = data.ColumnFields,
            PageFields = [HbText.Get(HbKeys.Tree.Command.OlapDetailLevel), .. data.PageFields],
            Rows = new List<OlapRowDto>(data.Rows.Count + years.Count + quarters.Count)
        };
        var byYear = OlapDetailCommand.Label(HbOlapDetailLevel.Year);
        var byQuarter = OlapDetailCommand.Label(HbOlapDetailLevel.Quarter);
        var byMonth = OlapDetailCommand.Label(HbOlapDetailLevel.Month);
        for (int i = 0; i < data.Rows.Count; i++)
        {
            var row = data.Rows[i];
            var year = row.RowHeaders[0];
            var month = int.Parse(row.RowHeaders[2], CultureInfo.InvariantCulture);
            Add(row, $"{year}-{month:00}", byMonth);
            if (quarters.Contains(i)) Add(row, $"{year}-Q{row.RowHeaders[1]}", byQuarter);
            if (years.Contains(i)) Add(row, year, byYear);
        }
        return source;

        void Add(OlapRowDto row, string period, string level) => source.Rows.Add(new OlapRowDto
        {
            RowHeaders = [period], ColumnHeaders = row.ColumnHeaders, PageHeaders = [level, .. row.PageHeaders], Value = row.Value
        });
    }

    internal static object[,] BuildBlock(OlapExportDto data, int first, int count, bool textPeriods = false)
    {
        var cells = new object[count, data.RowFields.Length + data.ColumnFields.Length + data.PageFields.Length + 1];
        for (int i = 0; i < count; i++)
        {
            var row = data.Rows[first + i];
            if (row.RowHeaders.Length != data.RowFields.Length || row.ColumnHeaders.Length != data.ColumnFields.Length ||
                row.PageHeaders.Length != data.PageFields.Length)
                throw new InvalidDataException(HbText.Get(HbKeys.Tree.Olap.ColumnsMismatch));

            int j = 0;
            foreach (var value in row.RowHeaders) cells[i, j++] = textPeriods ? value : (object)int.Parse(value, CultureInfo.InvariantCulture);
            foreach (var value in row.ColumnHeaders) cells[i, j++] = value;
            foreach (var value in row.PageHeaders) cells[i, j++] = value;
            cells[i, j] = (double)row.Value;
        }
        return cells;
    }

    internal static void PopulateWorkbook(dynamic book, IHbOlapReport report, OlapExportDto data, Func<object, dynamic> Track)
    {
        bool deposits = report.Code == "deposits";
        if (deposits) data = BuildDepositSource(data);
        ValidateSheetSize(data.Rows.Count);
        dynamic sheets = Track(book.Worksheets);
        dynamic source = Track(sheets[1]);
        string sourceName = HbText.Get(HbKeys.Tree.Olap.SheetData);
        source.Name = sourceName;
        var names = data.RowFields.Concat(data.ColumnFields).Concat(data.PageFields).Append(report.DataField).ToArray();
        int columns = names.Length;
        dynamic first = Track(source.Range["A1"]);
        var header = new object[1, columns];
        for (int i = 0; i < columns; i++) header[0, i] = names[i];
        Track(first.Resize[1, columns]).Value2 = header;

        // Text dimensions (including account names starting with '=') must never become Excel formulas.
        int textOffset = deposits ? 0 : data.RowFields.Length;
        int textColumns = columns - textOffset - 1;
        if (textColumns > 0)
        {
            dynamic textStart = Track(first.Offset[1, textOffset]);
            Track(textStart.Resize[data.Rows.Count, textColumns]).NumberFormat = "@";
        }
        const int blockSize = 10_000;
        for (int offset = 0; offset < data.Rows.Count; offset += blockSize)
        {
            int count = Math.Min(blockSize, data.Rows.Count - offset);
            dynamic start = Track(first.Offset[offset + 1, 0]);
            Track(start.Resize[count, columns]).Value2 = BuildBlock(data, offset, count, textPeriods: deposits);
        }

        dynamic caches = Track(book.PivotCaches());
        dynamic cache = Track(caches.Create(1, $"'{sourceName}'!R1C1:R{data.Rows.Count + 1}C{columns}")); // xlDatabase
        BuildPivot();

        void BuildPivot()
        {
            var periodFields = data.RowFields;
            var visibleLevels = deposits || report.DetailLevel == HbOlapDetailLevel.Month ? periodFields.Length : (int)report.DetailLevel;
            dynamic summary = Track(sheets.Add());
            summary.Name = HbText.Get(HbKeys.Tree.Olap.SheetSummary);
            dynamic anchor = Track(summary.Range[deposits ? "A5" : "A3"]);
            dynamic pivot = Track(cache.CreatePivotTable(anchor, "OlapReport"));
            void SetAxis(string[] names, int orientation)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    dynamic field = Track(pivot.PivotFields(names[i]));
                    field.Orientation = orientation;
                    field.Position = i + 1;
                    if (orientation != 3) field.Subtotals[1] = false;
                }
            }
            SetAxis(periodFields, 1); // xlRowField
            SetAxis(report.ColumnFields, 2); // xlColumnField
            SetAxis(data.PageFields, 3); // xlPageField
            if (deposits)
            {
                dynamic levelField = Track(pivot.PivotFields(data.PageFields[0]));
                levelField.CurrentPage = OlapDetailCommand.Label(report.DetailLevel);
            }
            // Do not total across currencies or add balance snapshots from different dates.
            pivot.RowGrand = false;
            pivot.ColumnGrand = false;
            int function = report.ConsolidationFunction switch
            {
                HbOlapConsolidationFunction.Sum => -4157, HbOlapConsolidationFunction.Avg => -4106,
                HbOlapConsolidationFunction.Max => -4136, HbOlapConsolidationFunction.Min => -4139,
                HbOlapConsolidationFunction.Count => -4112, _ => throw new InvalidDataException(HbText.Get(HbKeys.Tree.Olap.UnknownFunction))
            };
            dynamic measure = Track(pivot.PivotFields(report.DataField));
            Track(pivot.AddDataField(measure, report.DataField + HbText.Get(HbKeys.Tree.Olap.PivotMeasureSuffix), function));
            for (int level = periodFields.Length - 2; level >= visibleLevels - 1; level--)
            {
                dynamic field = Track(pivot.PivotFields(periodFields[level]));
                dynamic items = Track(field.PivotItems());
                for (int i = 1; i <= (int)items.Count; i++) Track(items.Item(i)).ShowDetail = false;
            }
            dynamic chartObjects = Track(summary.ChartObjects());
            dynamic pivotRange = Track(pivot.TableRange1);
            dynamic chartObject = Track(chartObjects.Add(pivotRange.Left + pivotRange.Width + 16, pivotRange.Top, 520, 300));
            dynamic chart = Track(chartObject.Chart);
            chart.SetSourceData(pivotRange);
            chart.ChartType = 51; // xlColumnClustered
            var chartSheetName = HbText.Get(HbKeys.Tree.Olap.SheetChart);
            chart = Track(chart.Location(1, chartSheetName)); // xlLocationAsNewSheet
            chart.HasTitle = true;
            Track(chart.ChartTitle).Text = report.DimensionName;
            summary.Activate();
        }
    }
}

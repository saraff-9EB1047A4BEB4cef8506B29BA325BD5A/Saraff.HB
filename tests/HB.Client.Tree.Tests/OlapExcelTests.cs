using HB.Contracts;
using System.Runtime.InteropServices;
using Xunit;

namespace HB.Client.Tree.Tests;

public sealed class OlapExcelTests
{
    [Fact]
    public void SourcePreservesDetailAndWritesChronologicalFieldsAsNumbers()
    {
        var export = new OlapExportDto { RowFields = ["Year", "Quarter", "Month"], ColumnFields = ["Currency", "Group", "Article"] };
        export.Rows.Add(new OlapRowDto { RowHeaders = ["2026", "4", "10"], ColumnHeaders = ["EUR", "Food", "=2+2"], Value = 1.25m });
        var cells = OlapExcel.BuildBlock(export, 0, 1);
        Assert.Equal(new object[] { 2026, 4, 10, "EUR", "Food", "=2+2", 1.25d }, cells.Cast<object>());
        OlapExcel.ValidateSheetSize(1_048_575);
        Assert.Throws<InvalidOperationException>(() => OlapExcel.ValidateSheetSize(1_048_576));
    }

    [Fact]
    public void ClosingFieldsKeepOnlyLatestSnapshotPerSeriesAndIncludeZero()
    {
        var export = new OlapExportDto { RowFields = ["Year", "Quarter", "Month"], ColumnFields = ["Currency", "Deposit"] };
        export.Rows.AddRange([Row("4", "12", "EUR", 0), Row("1", "3", "EUR", 100), Row("4", "10", "EUR", 120), Row("4", "11", "USD", 50)]);
        var source = OlapExcel.BuildDepositSource(export);
        Assert.Equal(9, source.Rows.Count);
        Assert.Equal(0m, Assert.Single(source.Rows, r => r.RowHeaders[0] == "2026" && r.ColumnHeaders[0] == "EUR").Value);
        Assert.Equal(100m, Assert.Single(source.Rows, r => r.RowHeaders[0] == "2026-Q1").Value);
        Assert.Equal(120m, Assert.Single(source.Rows, r => r.RowHeaders[0] == "2026-10").Value);

        static OlapRowDto Row(string quarter, string month, string currency, decimal balance) => new()
        {
            RowHeaders = ["2026", quarter, month], ColumnHeaders = [currency, "Savings"], Value = balance
        };
    }

    [Fact]
    public void ExcelCanExpandTheExportedPeriodAndUseArticleFields()
    {
        if (Environment.GetEnvironmentVariable("HB_TEST_EXCEL") != "1") return;
        WithWorkbook((book, track) =>
        {
            using var report = new ExpenseReport();
            var data = report.GetExportData();
            data.Rows.AddRange(Enumerable.Repeat(new OlapRowDto
            {
                RowHeaders = ["2026", "2", "4"], ColumnHeaders = ["EUR", "Food", "Bread"], Value = 0m
            }, 10_000));
            OlapExcel.PopulateWorkbook(book, report, data, track);
            dynamic summary = track(book.ActiveSheet);
            Assert.Equal(0, (int)track(summary.ChartObjects()).Count);
            dynamic charts = track(book.Charts);
            Assert.Equal(1, (int)charts.Count);
            dynamic source = track(track(book.Worksheets).Item(HB.Localization.HbText.Get(HB.Localization.HbKeys.Tree.Olap.SheetData)));
            Assert.Equal("Bread", (string)track(source.Range["F10003"]).Value2);
            Assert.Equal("=2+2", (string)track(source.Range["F3"]).Value2);
            dynamic pivot = track(track(summary.PivotTables()).Item(1));
            Assert.Equal((string)pivot.Name, (string)track(track(track(charts.Item(1)).PivotLayout).PivotTable).Name);
            Assert.Equal(3, (int)track(pivot.RowFields).Count);
            Assert.Equal(0, (int)track(pivot.PivotFields("Article")).Orientation); // xlHidden
            Assert.Equal(10d, (double)track(track(pivot.DataBodyRange).Cells[1, 1]).Value2);
            dynamic year = track(track(pivot.PivotFields("Year")).PivotItems(1));
            Assert.False((bool)year.ShowDetail);
            year.ShowDetail = true;
            Assert.True((bool)year.ShowDetail);
            dynamic quarter = track(track(pivot.PivotFields("Quarter")).PivotItems(1));
            Assert.False((bool)quarter.ShowDetail);
            quarter.ShowDetail = true;
            Assert.True((bool)quarter.ShowDetail);
            dynamic article = track(pivot.PivotFields("Article"));
            article.Orientation = 2;
            Assert.Equal(3, (int)track(pivot.ColumnFields).Count);
        });
    }

    [Theory]
    [InlineData(HbOlapDetailLevel.Year)]
    [InlineData(HbOlapDetailLevel.Quarter)]
    [InlineData(HbOlapDetailLevel.Month)]
    public void ExcelDepositPivotSwitchesBetweenClosingSnapshots(HbOlapDetailLevel initialLevel)
    {
        if (Environment.GetEnvironmentVariable("HB_TEST_EXCEL") != "1") return;
        WithWorkbook((book, track) =>
        {
            using var report = new ExpenseReport("deposits", initialLevel);
            var data = new OlapExportDto { RowFields = ["Year", "Quarter", "Month"], ColumnFields = ["Currency", "Group"] };
            data.Rows.AddRange([Row("1", "1", 75m), Row("1", "3", 100m), Row("4", "12", 0m)]);
            OlapExcel.PopulateWorkbook(book, report, data, track);
            dynamic sheet = track(book.ActiveSheet);
            Assert.Equal(0, (int)track(sheet.ChartObjects()).Count);
            Assert.Equal(1, (int)track(book.PivotCaches()).Count);
            dynamic sheets = track(book.Worksheets);
            int pivotCount = 0;
            for (int i = 1; i <= (int)sheets.Count; i++) pivotCount += (int)track(track(sheets.Item(i)).PivotTables()).Count;
            Assert.Equal(1, pivotCount);
            dynamic pivot = track(track(sheet.PivotTables()).Item(1));
            dynamic charts = track(book.Charts);
            Assert.Equal(1, (int)charts.Count);
            var chartName = HB.Localization.HbText.Get(HB.Localization.HbKeys.Tree.Olap.SheetChart);
            Assert.Equal((string)pivot.Name, (string)track(track(track(charts.Item(chartName)).PivotLayout).PivotTable).Name);
            var detailField = HB.Localization.HbText.Get(HB.Localization.HbKeys.Tree.Command.OlapDetailLevel);
            dynamic filter = track(pivot.PivotFields(detailField));
            Assert.Equal(Commands.OlapDetailCommand.Label(initialLevel), (string)track(filter.CurrentPage).Name);
            Assert.Equal(1, (int)track(pivot.RowFields).Count);
            foreach (var (level, expected) in new[] { (HbOlapDetailLevel.Year, 0d), (HbOlapDetailLevel.Quarter, 100d), (HbOlapDetailLevel.Month, 75d) })
            {
                filter.CurrentPage = Commands.OlapDetailCommand.Label(level);
                Assert.Equal(expected, (double)track(track(pivot.DataBodyRange).Cells[1, 1]).Value2);
            }
        });

        static OlapRowDto Row(string quarter, string month, decimal value) => new()
        {
            RowHeaders = ["2026", quarter, month], ColumnHeaders = ["EUR", "Savings"], Value = value
        };
    }

    private static void WithWorkbook(Action<dynamic, Func<object, dynamic>> test)
    {
        var type = Type.GetTypeFromProgID("Excel.Application", throwOnError: true)!;
        var references = new Stack<object>();
        dynamic Track(object value) { references.Push(value); return value; }
        dynamic app = Track(Activator.CreateInstance(type)!);
        try
        {
            app.DisplayAlerts = false;
            dynamic book = Track(Track(app.Workbooks).Add());
            test((object)book, Track);
        }
        finally
        {
            try { app.Quit(); }
            finally { while (references.TryPop(out var value)) Marshal.ReleaseComObject(value); }
        }
    }

    private sealed class ExpenseReport(string code = "expenses", HbOlapDetailLevel level = HbOlapDetailLevel.Year) : IHbOlapReport
    {
        public string Code => code;
        public string DimensionName => "Expenses";
        public HbOlapDetailLevel DetailLevel => level;
        public string[] RowFields => ["Year"];
        public string[] ColumnFields => ["Currency", "Group"];
        public string[] PageFields => [];
        public string DataField => "Total";
        public HbOlapConsolidationFunction ConsolidationFunction => HbOlapConsolidationFunction.Sum;
        public IReadOnlyList<OlapRowDto> GetData() => throw new NotSupportedException();
        public OlapExportDto GetExportData() => new()
        {
            RowFields = ["Year", "Quarter", "Month"], ColumnFields = ["Currency", "Group", "Article"],
            Rows = [new() { RowHeaders = ["2026", "1", "1"], ColumnHeaders = ["EUR", "Food", "Bread"], Value = 3m },
                    new() { RowHeaders = ["2026", "2", "4"], ColumnHeaders = ["EUR", "Food", "=2+2"], Value = 7m }]
        };
        public void Dispose() { }
    }
}

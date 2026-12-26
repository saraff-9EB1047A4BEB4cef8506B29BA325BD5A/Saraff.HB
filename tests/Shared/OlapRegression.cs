using HB.Application;
using HB.Bootstrap;
using HB.Contracts;
using HB.Domain;
using Xunit;

namespace HB.Tests;

internal static class OlapRegression
{
    public static async Task VerifyAsync(IHbSession session)
    {
        var accounts = session.GetService<IAccountsService>();
        var transactions = session.GetService<ITransactionsService>();
        var provider = session.GetService<IHbOlapReportProvider>();
        var start = new DateTime(2026, 4, 1);
        Task<int> Account(string name, AccountDomain domain, int? parent = null, bool group = false, string? code = null) =>
            accounts.AddAccountAsync(new Account { Name = name, Code = code ?? name, Domain = domain,
                ParentAccountId = parent, Kind = group ? AccountKind.Group : AccountKind.Article });
        int cash = await Account("EUR", AccountDomain.Currency);
        int salary = await Account("Salary", AccountDomain.Profit);
        int group = await Account("Food", AccountDomain.Expense, group: true, code: "20.1");
        int bread = await Account("Bread", AccountDomain.Expense, group, code: "20.1.1");
        int milk = await Account("Milk", AccountDomain.Expense, group, code: "20.1.2");
        int deposit = await Account("Savings", AccountDomain.Deposit);
        Task Post(int offset, int debit, int credit, decimal amount, OperationKind kind = OperationKind.None) =>
            transactions.AddTransactionAsync(new Transaction { Date = start.AddDays(offset).AddHours(18),
                DebitAccountId = debit, CreditAccountId = credit, Amount = amount, Quantity = 1, OperationKind = kind });

        await Post(-1, salary, cash, 300);
        await Post(-1, cash, bread, 12);
        await Post(-1, cash, deposit, 100, OperationKind.DepositTopUp);
        await Post(0, salary, cash, 60);
        await Post(0, cash, bread, 20);
        await Post(0, cash, deposit, 10, OperationKind.DepositTopUp);
        await Post(0, cash, deposit, 5, OperationKind.DepositInterest);
        await Post(0, deposit, cash, 4, OperationKind.DepositWithdrawal);
        await Post(1, cash, milk, 8);
        await Post(2, salary, cash, 1000);

        foreach (var level in new[] { HbOlapDetailLevel.Month, HbOlapDetailLevel.Quarter, HbOlapDetailLevel.Year })
        {
            var reports = provider.GetOlapReports(level, start, start.AddDays(1));
            try
            {
                Assert.Equal(7, reports.Length);
                string[] fields = new[] { "Год", "Квартал", "Месяц" }.Take((int)level).ToArray();
                string[] period = new[] { "2026", "2", "4" }.Take((int)level).ToArray();
                Check("Расходы", "Вид расхода", (period, "Food", 28m));
                Check("Доходы", "Наименование дохода", (period, "Salary", 60m));
                Check("Перечисления на депозиты", "Депозит", (period, "Savings", 6m));
                Check("Доходность депозитов", "Депозит", (period, "Savings", 5m));
                Check("Депозиты", "Депозит", (period, "Savings", 111m));
                Check("Отношение затрат к прибыли", "Тип", (period, "Затраты", 28m), (period, "Прибыль", 60m));
                // Opening cash 188; interest accrues to the deposit, not cash.
                if (level == HbOlapDetailLevel.Month)
                    Check("Ежедневные остатки", null, (period.Append("1").ToArray(), null, 222m),
                        (period.Append("2").ToArray(), null, 214m));
                else
                    Check("Ежедневные остатки", null, (period, null, 218m));

                string[] april = ["2026", "2", "4"];
                VerifyExport(reports, "expenses", ["Валюта", "Вид расхода", "Название расхода"],
                    (april, ["EUR", "Food", "Bread"], 20m), (april, ["EUR", "Food", "Milk"], 8m));
                VerifyExport(reports, "profits", ["Валюта", "Наименование дохода"], (april, ["EUR", "Salary"], 60m));
                VerifyExport(reports, "deposit-movement", ["Валюта", "Депозит"], (april, ["EUR", "Savings"], 6m));
                VerifyExport(reports, "deposit-interest", ["Валюта", "Депозит"], (april, ["EUR", "Savings"], 5m));
                VerifyExport(reports, "deposits", ["Валюта", "Депозит"], (april, ["EUR", "Savings"], 111m));
                VerifyExport(reports, "ratio", ["Валюта", "Тип"],
                    (april, ["EUR", "Затраты"], 28m), (april, ["EUR", "Прибыль"], 60m));
                VerifyExport(reports, "cash-balance", ["Валюта"],
                    ([.. april, "1"], ["EUR"], 222m), ([.. april, "2"], ["EUR"], 214m));

                void Check(string name, string? category, params (string[] Period, string? Category, decimal Value)[] expected)
                {
                    IHbOlapReport report = Assert.Single(reports, r => r.DimensionName == name);
                    bool balance = name == "Ежедневные остатки";
                    Assert.Equal(level, report.DetailLevel);
                    Assert.Equal(balance && level == HbOlapDetailLevel.Month ? fields.Append("День").ToArray() : fields, report.RowFields);
                    Assert.Equal(category == null ? new[] { "Валюта" } : new[] { "Валюта", category }, report.ColumnFields);
                    Assert.Empty(report.PageFields);
                    Assert.Equal(balance ? "Остаток" : "Итого", report.DataField);
                    Assert.Equal(balance ? HbOlapConsolidationFunction.Avg : HbOlapConsolidationFunction.Sum, report.ConsolidationFunction);
                    var rows = report.GetData();
                    Assert.Equal(expected.Length, rows.Count);
                    foreach (var cell in expected)
                    {
                        var columns = cell.Category == null ? new[] { "EUR" } : new[] { "EUR", cell.Category };
                        var row = Assert.Single(rows, r => r.RowHeaders.SequenceEqual(cell.Period) && r.ColumnHeaders.SequenceEqual(columns));
                        Assert.Empty(row.PageHeaders);
                        Assert.Equal(cell.Value, row.Value);
                    }
                }
            }
            finally
            {
                foreach (var report in reports) report.Dispose();
            }
        }

        // March and April belong to different quarters but the same year.
        var annual = provider.GetOlapReports(HbOlapDetailLevel.Year, null, null);
        try
        {
            var expense = Assert.Single(annual, r => r.DimensionName == "Расходы");
            var total = Assert.Single(expense.GetData());
            Assert.Equal(new[] { "2026" }, total.RowHeaders);
            Assert.Equal(new[] { "EUR", "Food" }, total.ColumnHeaders);
            Assert.Equal(40m, total.Value);
        }
        finally
        {
            foreach (var report in annual) report.Dispose();
        }

        var annualExport = provider.GetOlapReports(HbOlapDetailLevel.Year, start.AddDays(-1), start.AddDays(1));
        try
        {
            VerifyExport(annualExport, "expenses", ["Валюта", "Вид расхода", "Название расхода"],
                (["2026", "1", "3"], ["EUR", "Food", "Bread"], 12m),
                (["2026", "2", "4"], ["EUR", "Food", "Bread"], 20m),
                (["2026", "2", "4"], ["EUR", "Food", "Milk"], 8m));
        }
        finally
        {
            foreach (var report in annualExport) report.Dispose();
        }

        // May has no deposit activity; June closes it, and the July reopening is outside the range.
        await Post(63, deposit, cash, 111m, OperationKind.DepositWithdrawal); // June 3
        await Post(93, cash, deposit, 50m, OperationKind.DepositTopUp); // July 3
        var snapshots = provider.GetOlapReports(HbOlapDetailLevel.Year, start.AddMonths(1).AddDays(14), start.AddMonths(3).AddDays(1));
        try
        {
            VerifyExport(snapshots, "deposits", ["Валюта", "Депозит"],
                (["2026", "2", "5"], ["EUR", "Savings"], 111m),
                (["2026", "2", "6"], ["EUR", "Savings"], 0m));
            Assert.Empty(Assert.Single(snapshots, r => r.Code == "deposits").GetData());
        }
        finally
        {
            foreach (var report in snapshots) report.Dispose();
        }
    }

    private static void VerifyExport(IHbOlapReport[] reports, string code, string[] columnFields,
        params (string[] Period, string[] Columns, decimal Value)[] expected)
    {
        var export = Assert.Single(reports, r => r.Code == code).GetExportData();
        Assert.Equal(code == "cash-balance" ? ["Год", "Квартал", "Месяц", "День"] : new[] { "Год", "Квартал", "Месяц" }, export.RowFields);
        Assert.Equal(columnFields, export.ColumnFields);
        Assert.Empty(export.PageFields);
        Assert.Equal(expected.Length, export.Rows.Count);
        foreach (var cell in expected)
        {
            var row = Assert.Single(export.Rows, r => r.RowHeaders.SequenceEqual(cell.Period) && r.ColumnHeaders.SequenceEqual(cell.Columns));
            Assert.Empty(row.PageHeaders);
            Assert.Equal(cell.Value, row.Value);
        }
    }
}

using System.Globalization;
using HB.Application;
using HB.Bootstrap;
using HB.Contracts;
using HB.Domain;
using Xunit;

namespace HB.Bootstrap.Tests
{
    public sealed partial class BootstrapIntegrationTests
    {
        private sealed class UiCultureScope : IDisposable
        {
            private readonly CultureInfo _saved = CultureInfo.CurrentUICulture;

            public UiCultureScope(string culture)
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            }

            public void Dispose()
            {
                CultureInfo.CurrentUICulture = _saved;
            }
        }

        [Fact]
        public async Task Services_Errors_AreLocalizedByCurrentUICulture()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
            var accounts = session.GetService<IAccountsService>();

            using (new UiCultureScope("ru-RU"))
            {
                var error = await Assert.ThrowsAsync<HbException>(() => accounts.DeleteAccountAsync(987654));
                Assert.Equal("Счёт не найден.", error.Message);
            }

            using (new UiCultureScope("en-US"))
            {
                var error = await Assert.ThrowsAsync<HbException>(() => accounts.DeleteAccountAsync(987654));
                Assert.Equal("Account not found.", error.Message);
            }
        }

        [Fact]
        public void ReportsAndOlap_AreLocalizedWhilePathsAndCodesStayStable()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
            var reportProvider = session.GetService<IHbReportProvider>();
            var olapProvider = session.GetService<IHbOlapReportProvider>();

            string[] ruNames, enNames, ruPaths, enPaths;
            string ruOlapName, enOlapName, ruTotal, enTotal;
            string[] ruRowFields, enRowFields, ruColumnFields, enColumnFields;
            string[] ruCodes, enCodes;

            IHbOlapReport[] ruReports;
            using (new UiCultureScope("ru-RU"))
            {
                using var reporter = reportProvider.GetReporter(null, null);
                var nodes = reporter.GetReportNodes(null);
                ruNames = nodes.Select(n => n.Name).ToArray();
                ruPaths = nodes.Select(n => n.Path).ToArray();

                ruReports = olapProvider.GetOlapReports(HbOlapDetailLevel.Year, null, null);
                ruCodes = ruReports.Select(r => r.Code).ToArray();
                var expenses = Assert.Single(ruReports, r => r.Code == "expenses");
                ruOlapName = expenses.DimensionName;
                ruRowFields = expenses.RowFields;
                ruColumnFields = expenses.ColumnFields;
                ruTotal = expenses.DataField;
            }

            foreach (var report in ruReports)
            {
                report.Dispose();
            }

            IHbOlapReport[] enReports;
            using (new UiCultureScope("en-US"))
            {
                using var reporter = reportProvider.GetReporter(null, null);
                var nodes = reporter.GetReportNodes(null);
                enNames = nodes.Select(n => n.Name).ToArray();
                enPaths = nodes.Select(n => n.Path).ToArray();

                enReports = olapProvider.GetOlapReports(HbOlapDetailLevel.Year, null, null);
                enCodes = enReports.Select(r => r.Code).ToArray();
                var expenses = Assert.Single(enReports, r => r.Code == "expenses");
                enOlapName = expenses.DimensionName;
                enRowFields = expenses.RowFields;
                enColumnFields = expenses.ColumnFields;
                enTotal = expenses.DataField;
            }

            foreach (var report in enReports)
            {
                report.Dispose();
            }

            Assert.Equal(new[] { "Расходы", "Доходы", "Валюта", "Депозиты", "Обязательства" }, ruNames);
            Assert.Equal(new[] { "Expenses", "Income", "Currency", "Deposits", "Liabilities" }, enNames);
            Assert.Equal(new[] { "expenses", "profits", "currency", "deposits", "liabilities" }, ruPaths);
            Assert.Equal(ruPaths, enPaths);

            Assert.Equal(ruCodes, enCodes);
            Assert.Equal("Расходы", ruOlapName);
            Assert.Equal("Expenses", enOlapName);
            Assert.Equal(new[] { "Год" }, ruRowFields);
            Assert.Equal(new[] { "Year" }, enRowFields);
            Assert.Equal(new[] { "Валюта", "Вид расхода" }, ruColumnFields);
            Assert.Equal(new[] { "Currency", "Expense category" }, enColumnFields);
            Assert.Equal("Итого", ruTotal);
            Assert.Equal("Total", enTotal);
        }

        [Fact]
        public async Task OlapCategories_AreLocalized()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            var olapProvider = session.GetService<IHbOlapReportProvider>();

            int cash = await accounts.AddAccountAsync(new Account
            {
                Code = "Cash", Name = "Cash", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "EUR"
            });
            int food = await accounts.AddAccountAsync(new Account
            {
                Code = "Food", Name = "Food", Kind = AccountKind.Article, Domain = AccountDomain.Expense
            });
            int salary = await accounts.AddAccountAsync(new Account
            {
                Code = "Salary", Name = "Salary", Kind = AccountKind.Article, Domain = AccountDomain.Profit
            });
            var date = new DateTime(2026, 4, 10);
            await transactions.AddTransactionAsync(new Transaction
            {
                Date = date, DebitAccountId = cash, CreditAccountId = food, Amount = 10m, Quantity = 1m
            });
            await transactions.AddTransactionAsync(new Transaction
            {
                Date = date, DebitAccountId = salary, CreditAccountId = cash, Amount = 20m, Quantity = 1m
            });

            using var ruScope = new UiCultureScope("ru-RU");
            var ruReports = olapProvider.GetOlapReports(HbOlapDetailLevel.Month, date, date);
            string[] ruCategories;
            try
            {
                var ratio = Assert.Single(ruReports, r => r.Code == "ratio");
                ruCategories = ratio.GetData().Select(r => r.ColumnHeaders[1]).Distinct().OrderBy(x => x).ToArray();
            }
            finally
            {
                foreach (var report in ruReports) report.Dispose();
            }

            using var enScope = new UiCultureScope("en-US");
            var enReports = olapProvider.GetOlapReports(HbOlapDetailLevel.Month, date, date);
            string[] enCategories;
            try
            {
                var ratio = Assert.Single(enReports, r => r.Code == "ratio");
                enCategories = ratio.GetData().Select(r => r.ColumnHeaders[1]).Distinct().OrderBy(x => x).ToArray();
            }
            finally
            {
                foreach (var report in enReports) report.Dispose();
            }

            Assert.Equal(new[] { "Затраты", "Прибыль" }.OrderBy(x => x).ToArray(), ruCategories);
            Assert.Equal(new[] { "Expenses", "Income" }.OrderBy(x => x).ToArray(), enCategories);
        }
    }
}

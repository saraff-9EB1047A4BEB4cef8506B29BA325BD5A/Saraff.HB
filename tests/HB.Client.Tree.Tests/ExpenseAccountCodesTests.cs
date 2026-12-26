using HB.Domain;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class ExpenseAccountCodesTests
    {
        [Theory]
        [InlineData("20.10", true)]
        [InlineData("20.1", true)]
        [InlineData("20.10.1", true)]
        [InlineData("20", false)]
        [InlineData("21", false)]
        [InlineData("21.1", false)]
        [InlineData("G1", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsKindCode_AcceptsOnlySubaccountsOf20(string? code, bool expected)
        {
            Assert.Equal(expected, ExpenseAccountCodes.IsKindCode(code));
        }

        [Fact]
        public void IsKindGroup_RequiresExpenseGroupWithKindCode()
        {
            Assert.True(ExpenseAccountCodes.IsKindGroup(new Account
            {
                Code = "20.10",
                Kind = AccountKind.Group,
                Domain = AccountDomain.Expense
            }));
            Assert.False(ExpenseAccountCodes.IsKindGroup(new Account
            {
                Code = "20.10",
                Kind = AccountKind.Article,
                Domain = AccountDomain.Expense
            }));
            Assert.False(ExpenseAccountCodes.IsKindGroup(new Account
            {
                Code = "20",
                Kind = AccountKind.Group,
                Domain = AccountDomain.Expense
            }));
            Assert.False(ExpenseAccountCodes.IsKindGroup(new Account
            {
                Code = "20.10",
                Kind = AccountKind.Group,
                Domain = AccountDomain.Profit
            }));
        }

        [Fact]
        public void NextGroupCode_UsesNextFreeSecondLevelNumber()
        {
            var accounts = new[]
            {
                new Account { Id = 1, Code = "20", Name = "расходы", Kind = AccountKind.Group, Domain = AccountDomain.Expense },
                new Account { Id = 2, Code = "20.10", Name = "Food", Kind = AccountKind.Group, Domain = AccountDomain.Expense, ParentAccountId = 1 },
                new Account { Id = 3, Code = "20.10.1", Name = "Bread", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 2 },
                new Account { Id = 4, Code = "20.2", Name = "Transport", Kind = AccountKind.Group, Domain = AccountDomain.Expense, ParentAccountId = 1 },
                new Account { Id = 5, Code = "G1", Name = "Legacy", Kind = AccountKind.Group, Domain = AccountDomain.Expense }
            };

            Assert.Equal("20.11", ExpenseAccountCodes.NextGroupCode(accounts));
            Assert.Equal("20.1", ExpenseAccountCodes.NextGroupCode(Array.Empty<Account>()));
        }

        [Fact]
        public void NextGroupCode_SkipsExistingCodesCaseInsensitively()
        {
            var accounts = new[]
            {
                new Account { Id = 1, Code = "20.01", Name = "One", Kind = AccountKind.Group, Domain = AccountDomain.Expense },
                new Account { Id = 2, Code = "20.1", Name = "One again", Kind = AccountKind.Group, Domain = AccountDomain.Expense }
            };

            Assert.Equal("20.2", ExpenseAccountCodes.NextGroupCode(accounts));
        }
    }
}

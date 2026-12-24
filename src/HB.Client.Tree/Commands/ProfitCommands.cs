using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Commands
{
    public sealed class AddProfitCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddProfit);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var today = DateTime.Today;
            var date = node is OperationsMonthNode month && (month.Year != today.Year || month.Month != today.Month)
                ? new DateTime(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month))
                : today;
            ProfitEditor.Open(tree, node, date);
        }
    }

    public sealed class EditProfitCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.EditProfit);

        public override string ImageKey => HbIcons.Edit;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is OperationNode operation)
            {
                ProfitEditor.Open(tree, node, operation.Transaction.Date, operation.Transaction);
            }
        }
    }

    public sealed class DeleteProfitCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.DeleteProfit);

        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not OperationNode operation || BranchRefresh.FindBranch(tree, node) is not ProfitsNode branch)
            {
                return;
            }

            var text = HbText.Format(HbKeys.Tree.Command.DeleteProfitConfirm, operation.Comment, operation.Transaction.Date.ToString("d"), operation.Value);
            if (MessageBox.Show(tree as IWin32Window, text, Name, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                operation.Session.GetService<ITransactionsService>().DeleteTransactionAsync(operation.Transaction.Id).GetAwaiter().GetResult();
                BranchRefresh.RefreshAndSelect(tree, branch, operation.Transaction.Date);
            }
            catch (Exception ex)
            {
                MessageBox.Show(tree as IWin32Window, ex.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class ProfitEditor
    {
        public static void Open(IHbTree tree, IHbTreeNode node, DateTime date, Transaction? original = null)
        {
            if (BranchRefresh.FindBranch(tree, node) is not ProfitsNode branch)
            {
                return;
            }

            var owner = tree as IWin32Window;
            try
            {
                var session = branch.Session;
                var accountsService = session.GetService<IAccountsService>();
                var transactionsService = session.GetService<ITransactionsService>();
                var accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
                long savedId = original?.Id ?? 0;
                DateTime savedDate = date;
                var saved = false;

                void Save(ProfitDraft draft)
                {
                    var transaction = new Transaction
                    {
                        Id = original?.Id ?? 0,
                        Date = draft.Date,
                        DebitAccountId = draft.ProfitAccountId,
                        CreditAccountId = draft.CurrencyAccountId,
                        Amount = draft.Amount,
                        Quantity = original?.Quantity ?? 1m,
                        OperationKind = OperationKind.None,
                        Comment = original?.Comment ?? string.Empty,
                        CounterpartyName = original?.CounterpartyName
                    };
                    if (original is null)
                    {
                        savedId = transactionsService.AddTransactionAsync(transaction).GetAwaiter().GetResult();
                    }
                    else
                    {
                        transactionsService.UpdateTransactionAsync(transaction).GetAwaiter().GetResult();
                    }
                    savedDate = draft.Date;
                    saved = true;
                }

                using var form = new AddProfitForm(accounts, date, original, Save, (name, code) => OperationAccounts.Create(accountsService, name, code));
                form.ShowDialog(owner);
                if (saved)
                {
                    BranchRefresh.RefreshAndSelect(tree, branch, savedDate, savedId);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, original is null ? HbText.Get(HbKeys.Tree.Command.AddProfitCaption) : HbText.Get(HbKeys.Tree.Command.EditProfitCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class OperationAccounts
    {
        public static Account Create(IAccountsService service, string name, string? currencyCode,
            AccountDomain articleDomain = AccountDomain.Profit, string? articleGroupCode = null)
        {
            if (name.Length > 256)
            {
                throw new ArgumentException(HbText.Get(HbKeys.Errors.Account.NameTooLong));
            }
            if (HbComboBoxSearch.IsHiddenValue(name) || HbComboBoxSearch.IsHiddenValue(currencyCode))
            {
                throw new ArgumentException(HbText.Get(HbKeys.Tree.Error.NameAndCodeStartWithDot));
            }
            if (currencyCode is not null && (currencyCode.Length != 3 || !currencyCode.All(char.IsAsciiLetterUpper)))
            {
                throw new ArgumentException(HbText.Get(HbKeys.Tree.Error.EnterCurrencyCodeExample));
            }

            var accounts = service.GetAccountsAsync().GetAwaiter().GetResult();
            var domain = currencyCode is null ? articleDomain : AccountDomain.Currency;
            var existing = accounts.FirstOrDefault(a => a.Domain == domain && a.Kind == AccountKind.Article
                && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)
                && (currencyCode is null || string.Equals(a.CurrencyCode, currencyCode, StringComparison.OrdinalIgnoreCase))
                && (currencyCode is not null || articleGroupCode is null || a.Code.StartsWith(articleGroupCode + ".", StringComparison.Ordinal)));
            if (existing is not null)
            {
                return existing;
            }

            var groupCode = domain switch
            {
                AccountDomain.Currency => "2",
                AccountDomain.Deposit => "3",
                _ => articleGroupCode ?? "30"
            };
            var codes = accounts.Select(a => a.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int suffix = 1;
            while (codes.Contains($"{groupCode}.{suffix}"))
            {
                suffix++;
            }

            var account = new Account
            {
                Code = $"{groupCode}.{suffix}",
                Name = name,
                Kind = AccountKind.Article,
                Domain = domain,
                ParentAccountId = accounts.FirstOrDefault(a => a.Code == groupCode && a.Domain == domain && a.Kind == AccountKind.Group)?.Id,
                CurrencyCode = currencyCode
            };
            account.Id = service.AddAccountAsync(account).GetAwaiter().GetResult();
            return account;
        }
    }
}

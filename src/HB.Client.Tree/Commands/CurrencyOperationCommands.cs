using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Commands
{
    public sealed class AddCurrencyOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddCurrencyOperation);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var today = DateTime.Today;
            var date = node switch
            {
                OperationsDateNode day => day.Date,
                OperationsMonthNode month when month.Year != today.Year || month.Month != today.Month =>
                    new DateTime(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month)),
                _ => today
            };
            CurrencyOperationEditor.Open(tree, node, date);
        }
    }

    public sealed class EditCurrencyOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.EditCurrencyOperation);

        public override string ImageKey => HbIcons.Edit;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is OperationNode operation)
            {
                CurrencyOperationEditor.Open(tree, node, operation.Transaction.Date, operation.Transaction);
            }
        }
    }

    public sealed class DeleteCurrencyOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.DeleteCurrencyOperation);

        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not OperationNode operation || BranchRefresh.FindBranch(tree, node) is not CurrencyOperationsNode branch)
            {
                return;
            }

            var owner = tree as IWin32Window;
            var transaction = operation.Transaction;
            if (MessageBox.Show(owner, HbText.Format(HbKeys.Tree.Command.DeleteCurrencyOperationConfirm, transaction.Date.ToString("d"), operation.Name, operation.Value),
                Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                branch.Session.GetService<ITransactionsService>().DeleteTransactionAsync(transaction.Id).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            CurrencyOperationEditor.Refresh(tree, branch, transaction.Date, null, HbText.Get(HbKeys.Tree.Command.OperationDeletedTreeOutdated));
        }
    }

    internal static class CurrencyOperationEditor
    {
        public static void Open(IHbTree tree, IHbTreeNode node, DateTime date, Transaction? original = null)
        {
            if (BranchRefresh.FindBranch(tree, node) is not CurrencyOperationsNode branch)
            {
                return;
            }

            var owner = tree as IWin32Window;
            try
            {
                var session = branch.Session;
                var accountService = session.GetService<IAccountsService>();
                var transactions = session.GetService<ITransactionsService>();
                var accounts = accountService.GetAccountsAsync().GetAwaiter().GetResult();
                var baseGroup = accounts.FirstOrDefault(a => a.Code == "1");
                var currencies = accounts.Where(a => a.Domain == AccountDomain.Currency && a.Kind == AccountKind.Article
                    && !string.IsNullOrWhiteSpace(a.CurrencyCode)).ToList();
                var baseAccounts = currencies.Where(a => baseGroup is not null && a.ParentAccountId == baseGroup.Id)
                    .OrderBy(a => a.Code, new BaseCodeComparer()).ToList();
                var foreign = currencies.Except(baseAccounts).ToList();
                var baseAccount = baseAccounts.LastOrDefault();
                CurrencyDraft? initial = null;
                if (original is not null)
                {
                    var source = currencies.FirstOrDefault(a => a.Id == original.DebitAccountId);
                    var destination = currencies.FirstOrDefault(a => a.Id == original.CreditAccountId);
                    if (source is null || destination is null)
                    {
                        throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.CurrencyAccountsNotFound));
                    }

                    var (from, to) = original.GetAccountAmounts();
                    initial = new CurrencyDraft(original.Date, original.OperationKind, source, from, destination, to);
                    // Keep the original base account for historical purchases and sales.
                    baseAccount = original.OperationKind switch
                    {
                        OperationKind.Purchase => source,
                        OperationKind.Sale => destination,
                        _ => baseAccount
                    };
                    foreign.RemoveAll(a => a.Id == baseAccount?.Id);
                }

                var savedId = original?.Id ?? 0;
                var savedDate = date;
                var saved = false;
                void Save(CurrencyDraft draft)
                {
                    var isSale = draft.Kind == OperationKind.Sale;
                    var transaction = new Transaction
                    {
                        Id = original?.Id ?? 0,
                        Date = draft.Date,
                        DebitAccountId = draft.Source.Id,
                        CreditAccountId = draft.Destination.Id,
                        Amount = isSale ? draft.DestinationAmount : draft.SourceAmount,
                        Quantity = isSale ? draft.SourceAmount : draft.DestinationAmount,
                        OperationKind = draft.Kind,
                        Comment = original?.Comment ?? string.Empty,
                        CounterpartyName = original?.CounterpartyName
                    };
                    if (original is null)
                    {
                        savedId = transactions.AddTransactionAsync(transaction).GetAwaiter().GetResult();
                    }
                    else
                    {
                        transactions.UpdateTransactionAsync(transaction).GetAwaiter().GetResult();
                    }
                    savedDate = draft.Date;
                    saved = true;
                }

                Account CreateCurrency(string name, string code)
                {
                    bool Matches(Account a) => string.Equals(a.CurrencyCode, code, StringComparison.OrdinalIgnoreCase);
                    if (baseAccounts.Any(Matches) || (baseAccount is not null && Matches(baseAccount)))
                    {
                        throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.CurrencyCodeUsedByBase));
                    }
                    if (foreign.FirstOrDefault(Matches) is { } existing)
                    {
                        return existing;
                    }
                    var created = OperationAccounts.Create(accountService, name, code);
                    foreign.Add(created);
                    return created;
                }

                using var form = new CurrencyOperationForm(date, baseAccounts, baseAccount, foreign, initial, Save, CreateCurrency);
                form.ShowDialog(owner);
                if (saved)
                {
                    Refresh(tree, branch, savedDate, savedId, HbText.Get(HbKeys.Tree.Command.OperationSavedTreeOutdated));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, original is null ? HbText.Get(HbKeys.Tree.Command.AddCurrencyOperationCaption) : HbText.Get(HbKeys.Tree.Command.EditCurrencyOperationCaption),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static void Refresh(IHbTree tree, CurrencyOperationsNode branch, DateTime date, long? id, string warning)
        {
            try
            {
                BranchRefresh.RefreshAndSelect(tree, branch, date, id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(tree as IWin32Window, ex.Message, warning, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}

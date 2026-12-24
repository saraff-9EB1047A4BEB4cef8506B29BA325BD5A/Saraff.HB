using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Commands
{
    public sealed class AddDepositOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddDepositOperation);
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
            DepositOperationEditor.Open(tree, node, date);
        }
    }

    public sealed class EditDepositOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.EditDepositOperation);
        public override string ImageKey => HbIcons.Edit;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is OperationNode operation)
            {
                DepositOperationEditor.Open(tree, node, operation.Transaction.Date, operation.Transaction);
            }
        }
    }

    public sealed class DeleteDepositOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.DeleteDepositOperation);
        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not OperationNode operation || BranchRefresh.FindBranch(tree, node) is not DepositsNode branch)
            {
                return;
            }

            var owner = tree as IWin32Window;
            var tx = operation.Transaction;
            if (MessageBox.Show(owner, HbText.Format(HbKeys.Tree.Command.DeleteDepositOperationConfirm, operation.Comment, operation.Name, tx.Date.ToString("d"), operation.Value),
                Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                branch.Session.GetService<ITransactionsService>().DeleteTransactionAsync(tx.Id).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            DepositOperationEditor.Refresh(tree, branch, tx.Date, null, HbText.Get(HbKeys.Tree.Command.OperationDeletedTreeOutdated));
        }
    }

    internal static class DepositOperationEditor
    {
        public static void Open(IHbTree tree, IHbTreeNode node, DateTime date, Transaction? original = null)
        {
            if (BranchRefresh.FindBranch(tree, node) is not DepositsNode branch)
            {
                return;
            }

            var owner = tree as IWin32Window;
            try
            {
                var session = branch.Session;
                var accountsService = session.GetService<IAccountsService>();
                var transactions = session.GetService<ITransactionsService>();
                var accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
                (DateTime Date, long Id)? saved = null;

                void Save(DepositDraft draft)
                {
                    var tx = draft.ToTransaction(original);
                    if (original is null)
                    {
                        tx.Id = transactions.AddTransactionAsync(tx).GetAwaiter().GetResult();
                    }
                    else
                    {
                        transactions.UpdateTransactionAsync(tx).GetAwaiter().GetResult();
                    }
                    saved = (tx.Date, tx.Id);
                }

                using var form = new DepositOperationForm(accounts, date, original, Save,
                    (name, code) => OperationAccounts.Create(accountsService, name, code, AccountDomain.Deposit));
                form.ShowDialog(owner);
                // In batch mode earlier saves still count if the user cancels the last draft.
                if (saved is { } result)
                {
                    Refresh(tree, branch, result.Date, result.Id, HbText.Get(HbKeys.Tree.Command.OperationSavedTreeOutdated));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, original is null ? HbText.Get(HbKeys.Tree.Command.AddDepositOperationCaption) : HbText.Get(HbKeys.Tree.Command.EditDepositOperationCaption),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static void Refresh(IHbTree tree, DepositsNode branch, DateTime date, long? id, string warning)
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

using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Commands
{
    public sealed class AddLiabilityOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddLiabilityOperation);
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
            LiabilityOperationEditor.Open(tree, node, date);
        }
    }

    public sealed class EditLiabilityOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.EditLiabilityOperation);
        public override string ImageKey => HbIcons.Edit;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is OperationNode operation)
            {
                LiabilityOperationEditor.Open(tree, node, operation.Transaction.Date, operation.Transaction);
            }
        }
    }

    public sealed class DeleteLiabilityOperationCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.DeleteLiabilityOperation);
        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not OperationNode operation || BranchRefresh.FindBranch(tree, node) is not LiabilitiesNode branch)
            {
                return;
            }

            var owner = tree as IWin32Window;
            var tx = operation.Transaction;
            if (MessageBox.Show(owner, HbText.Format(HbKeys.Tree.Command.DeleteLiabilityOperationConfirm, operation.Comment, tx.Date.ToString("d"), operation.Name, operation.Value),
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

            LiabilityOperationEditor.Refresh(tree, branch, tx.Date, null, HbText.Get(HbKeys.Tree.Command.OperationDeletedTreeOutdated));
        }
    }

    internal static class LiabilityOperationEditor
    {
        public static void Open(IHbTree tree, IHbTreeNode node, DateTime date, Transaction? original = null)
        {
            if (BranchRefresh.FindBranch(tree, node) is not LiabilitiesNode branch)
            {
                return;
            }

            var owner = tree as IWin32Window;
            try
            {
                var accountsService = branch.Session.GetService<IAccountsService>();
                var transactions = branch.Session.GetService<ITransactionsService>();
                var accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
                (DateTime Date, long Id)? saved = null;

                void Save(LiabilityDraft draft)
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

                using var form = new LiabilityOperationForm(accounts, date, original, Save,
                    (name, code, kind) => OperationAccounts.Create(accountsService, name, code,
                        AccountDomain.Liability, LiabilityDraft.GetGroupCode(kind)));
                form.ShowDialog(owner);
                if (saved is { } result)
                {
                    Refresh(tree, branch, result.Date, result.Id, HbText.Get(HbKeys.Tree.Command.OperationSavedTreeOutdated));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, original is null ? HbText.Get(HbKeys.Tree.Command.AddLiabilityOperationCaption) : HbText.Get(HbKeys.Tree.Command.EditLiabilityOperationCaption),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static void Refresh(IHbTree tree, LiabilitiesNode branch, DateTime date, long? id, string warning)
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

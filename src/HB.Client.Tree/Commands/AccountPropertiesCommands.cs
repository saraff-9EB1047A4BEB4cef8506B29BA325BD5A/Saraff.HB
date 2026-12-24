using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Commands
{
    public sealed class OpenPropertiesCommand : HbTreeNodeCommand
    {
        private readonly string _title;
        private readonly AccountDomain _domain;

        public OpenPropertiesCommand(string title, AccountDomain domain)
        {
            _title = title;
            _domain = domain;
        }

        public override string Name => HbText.Get(HbKeys.Tree.Command.Properties);

        public override string ImageKey => HbIcons.Properties;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (!tree.CanOpenInNewTab || node is not TablespaceChildNode branch)
            {
                return;
            }

            try
            {
                var accounts = branch.Session.GetService<IAccountsService>();
                var title = string.IsNullOrWhiteSpace(node.Name) ? _title : node.Name;
                AccountPropertiesRootNode root = _domain switch
                {
                    AccountDomain.Expense => new ExpensePropertiesRootNode(branch.TablespaceName, title, accounts),
                    AccountDomain.Profit => new ProfitPropertiesRootNode(branch.TablespaceName, title, accounts),
                    AccountDomain.Currency => new CurrencyPropertiesRootNode(branch.TablespaceName, title, accounts),
                    AccountDomain.Deposit => new DepositPropertiesRootNode(branch.TablespaceName, title, accounts),
                    AccountDomain.Liability => new LiabilityPropertiesRootNode(branch.TablespaceName, title, accounts),
                    _ => throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.UnknownPropertyType))
                };
                tree.OpenInNewTab(root);
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, HbText.Get(HbKeys.Tree.Command.Properties), ex);
            }
        }
    }

    public sealed class AddExpenseGroupPropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddGroup);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not ExpensePropertiesRootNode root)
            {
                return;
            }

            var name = AccountPropertyCommandHelper.PromptName(tree, HbText.Get(HbKeys.Tree.Prompt.NewExpenseGroup));
            if (name is null)
            {
                return;
            }

            try
            {
                var accounts = AccountPropertyCommandHelper.Load(root.AccountsService);
                if (accounts.Any(a => a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Group
                    && AccountPropertyCommandHelper.NameEquals(a.Name, name)))
                {
                    throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.GroupNameExists));
                }

                ExpenseCommandHelper.CreateGroup(root.AccountsService, name);
                AccountPropertyCommandHelper.RefreshTree(tree, root);
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class AddExpenseArticlePropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddArticle);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not ExpenseGroupPropertyNode group)
            {
                return;
            }

            var name = AccountPropertyCommandHelper.PromptName(tree, HbText.Get(HbKeys.Tree.Prompt.NewExpenseArticle));
            if (name is null)
            {
                return;
            }

            try
            {
                var accounts = AccountPropertyCommandHelper.Load(group.AccountsService);
                if (accounts.Any(a => a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Article
                    && a.ParentAccountId == group.Account.Id && AccountPropertyCommandHelper.NameEquals(a.Name, name)))
                {
                    throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.ArticleNameExistsInGroup));
                }

                var root = AccountPropertyCommandHelper.FindRoot(tree, group);
                var parentPath = AccountPropertyCommandHelper.GroupPath(tree, group);
                ExpenseCommandHelper.CreateArticle(group.AccountsService, group.Account, name);
                if (root is not null)
                {
                    root = AccountPropertyCommandHelper.RefreshTree(tree, root);
                }

                if (root is not null)
                {
                    AccountPropertyCommandHelper.RestoreGroupExpansion(tree, root, parentPath);
                }
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class AddProfitPropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddProfit);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not ProfitPropertiesRootNode root)
            {
                return;
            }

            var name = AccountPropertyCommandHelper.PromptName(tree, HbText.Get(HbKeys.Tree.Prompt.NewProfit));
            if (name is null)
            {
                return;
            }

            try
            {
                var accounts = AccountPropertyCommandHelper.Load(root.AccountsService);
                if (accounts.Any(a => a.Domain == AccountDomain.Profit && a.Kind == AccountKind.Article
                    && AccountPropertyCommandHelper.NameEquals(a.Name, name)))
                {
                    throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.ProfitNameExists));
                }

                OperationAccounts.Create(root.AccountsService, name, null, AccountDomain.Profit);
                AccountPropertyCommandHelper.RefreshTree(tree, root);
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class AddDepositPropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddDeposit);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not DepositPropertiesRootNode root)
            {
                return;
            }

            var name = AccountPropertyCommandHelper.PromptName(tree, HbText.Get(HbKeys.Tree.Prompt.NewDeposit));
            if (name is null)
            {
                return;
            }

            try
            {
                var accounts = AccountPropertyCommandHelper.Load(root.AccountsService);
                if (accounts.Any(a => a.Domain == AccountDomain.Deposit && a.Kind == AccountKind.Article
                    && AccountPropertyCommandHelper.NameEquals(a.Name, name)))
                {
                    throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.DepositNameExists));
                }

                OperationAccounts.Create(root.AccountsService, name, null, AccountDomain.Deposit);
                AccountPropertyCommandHelper.RefreshTree(tree, root);
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class AddCurrencyPropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddCurrency);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not CurrencyPropertiesRootNode root)
            {
                return;
            }

            using var dialog = new CurrencyPropertyDialog(HbText.Get(HbKeys.Tree.Prompt.NewCurrency));
            if (dialog.ShowDialog(tree as IWin32Window) != DialogResult.OK)
            {
                return;
            }

            var name = dialog.CurrencyName;
            var code = dialog.CurrencyCode;
            try
            {
                if (!AccountPropertyCommandHelper.IsValidName(name, out var error))
                {
                    throw new InvalidOperationException(error);
                }

                var accounts = AccountPropertyCommandHelper.Load(root.AccountsService);
                if (accounts.Any(a => a.Domain == AccountDomain.Currency && a.Kind == AccountKind.Article
                    && AccountPropertyCommandHelper.NameEquals(a.Name, name)))
                {
                    throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.CurrencyNameExists));
                }

                if (accounts.Any(a => a.Domain == AccountDomain.Currency && a.Kind == AccountKind.Article
                    && string.Equals(a.CurrencyCode, code, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException(HbText.Get(HbKeys.Errors.Account.CurrencyCodeDuplicate));
                }

                OperationAccounts.Create(root.AccountsService, name, code);
                AccountPropertyCommandHelper.RefreshTree(tree, root);
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class AddLiabilityCounterpartyPropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddCounterparty);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not LiabilityKindPropertyNode group)
            {
                return;
            }

            var title = group.GroupCode == "6" ? HbText.Get(HbKeys.Tree.Prompt.NewDebtor) : HbText.Get(HbKeys.Tree.Prompt.NewCreditor);
            var name = AccountPropertyCommandHelper.PromptName(tree, title);
            if (name is null)
            {
                return;
            }

            try
            {
                var accounts = AccountPropertyCommandHelper.Load(group.AccountsService);
                if (accounts.Any(a => a.Kind == AccountKind.Article
                    && LiabilityDraft.IsCounterparty(a, group.OperationKind)
                    && AccountPropertyCommandHelper.NameEquals(a.Name, name)))
                {
                    throw new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.CounterpartyNameExists));
                }

                var root = AccountPropertyCommandHelper.FindRoot(tree, group);
                var parentPath = AccountPropertyCommandHelper.GroupPath(tree, group);
                OperationAccounts.Create(group.AccountsService, name, null, AccountDomain.Liability, group.GroupCode);
                if (root is not null)
                {
                    root = AccountPropertyCommandHelper.RefreshTree(tree, root);
                }

                if (root is not null)
                {
                    AccountPropertyCommandHelper.RestoreGroupExpansion(tree, root, parentPath);
                }
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class MoveExpenseArticlePropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.MoveToGroup);

        public override string ImageKey => HbIcons.Move;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not ExpenseArticlePropertyNode item)
            {
                return;
            }

            var owner = tree as IWin32Window;
            IReadOnlyList<Account> accounts;
            IReadOnlyList<ExpenseGroupTarget> targets;
            try
            {
                accounts = AccountPropertyCommandHelper.Load(item.AccountsService);
                targets = ExpensePropertyTargets.BuildMoveTargets(item.Account, accounts);
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
                return;
            }

            if (targets.Count == 0)
            {
                MessageBox.Show(owner, HbText.Get(HbKeys.Tree.Admin.NoOtherGroups), Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new ExpenseMoveDialog(
                item.Account,
                ExpensePropertyTargets.GroupPath(accounts, item.Account.ParentAccountId),
                targets);
            if (dialog.ShowDialog(owner) != DialogResult.OK || dialog.SelectedGroup is not Account target)
            {
                return;
            }

            var root = AccountPropertyCommandHelper.FindRoot(tree, item);
            var targetPath = new List<object>(AccountPropertyCommandHelper.BuildAccountPath(accounts, target.Id))
            {
                item.Account.Id
            };

            try
            {
                item.AccountsService.MoveExpenseArticleAsync(item.Account.Id, target.Id).GetAwaiter().GetResult();
                if (root is not null)
                {
                    root = AccountPropertyCommandHelper.RefreshTree(tree, root);
                }

                if (root is not null)
                {
                    AccountPropertyCommandHelper.RestoreGroupExpansion(tree, root, targetPath);
                }
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class MergeExpenseArticlePropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.Merge);

        public override string ImageKey => HbIcons.Merge;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not ExpenseArticlePropertyNode item)
            {
                return;
            }

            var owner = tree as IWin32Window;
            IReadOnlyList<Account> accounts;
            IReadOnlyList<ExpenseArticleTarget> targets;
            try
            {
                accounts = AccountPropertyCommandHelper.Load(item.AccountsService);
                targets = ExpensePropertyTargets.BuildMergeTargets(item.Account, accounts);
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
                return;
            }

            if (targets.Count == 0)
            {
                MessageBox.Show(owner, HbText.Get(HbKeys.Tree.Admin.NoArticlesToMerge), Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new ExpenseMergeDialog(
                item.Account,
                ExpensePropertyTargets.GroupPath(accounts, item.Account.ParentAccountId),
                targets);
            if (dialog.ShowDialog(owner) != DialogResult.OK || dialog.SelectedDestination is not Account destination)
            {
                return;
            }

            var confirmation = HbText.Format(HbKeys.Tree.Command.MergeConfirm, item.Account.Name, destination.Name);
            if (MessageBox.Show(owner, confirmation, Name, MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            var root = AccountPropertyCommandHelper.FindRoot(tree, item);
            var destinationPath = AccountPropertyCommandHelper.BuildAccountPath(accounts, destination.Id);

            try
            {
                item.AccountsService.MergeExpenseArticlesAsync(item.Account.Id, destination.Id).GetAwaiter().GetResult();
                if (root is not null)
                {
                    root = AccountPropertyCommandHelper.RefreshTree(tree, root);
                }

                if (root is not null)
                {
                    AccountPropertyCommandHelper.RestoreGroupExpansion(tree, root, destinationPath);
                }
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class RenameAccountPropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.Rename);

        public override string ImageKey => HbIcons.Edit;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not AccountPropertyNode item)
            {
                return;
            }

            var title = item.Account.Kind == AccountKind.Group ? HbText.Get(HbKeys.Tree.Prompt.RenameGroup) : HbText.Get(HbKeys.Tree.Prompt.Rename);
            var name = AccountPropertyCommandHelper.PromptName(tree, title, item.Account.Name);
            if (name is null || string.Equals(name, item.Account.Name, StringComparison.Ordinal))
            {
                return;
            }

            var parentPath = AccountPropertyCommandHelper.GroupPath(tree, item);
            var root = AccountPropertyCommandHelper.FindRoot(tree, item);
            try
            {
                var updated = AccountPropertyCommandHelper.Clone(item.Account);
                updated.Name = name;
                item.AccountsService.UpdateAccountAsync(updated).GetAwaiter().GetResult();
                if (root is not null)
                {
                    root = AccountPropertyCommandHelper.RefreshTree(tree, root);
                }

                if (root is not null)
                {
                    AccountPropertyCommandHelper.RestoreGroupExpansion(tree, root, parentPath);
                }
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class ToggleHiddenAccountPropertyCommand : HbTreeNodeCommand
    {
        private readonly IAccountPropertyTarget _target;

        public ToggleHiddenAccountPropertyCommand(IAccountPropertyTarget target)
        {
            _target = target;
        }

        public override string Name => IsHidden(_target.Account.Name) ? HbText.Get(HbKeys.Tree.Command.Show) : HbText.Get(HbKeys.Tree.Command.Hide);

        public override string ImageKey => IsHidden(_target.Account.Name) ? HbIcons.Enable : HbIcons.Disable;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var target = node as IAccountPropertyTarget ?? _target;
            var account = target.Account;
            var newName = IsHidden(account.Name) ? account.Name.Substring(1) : "." + account.Name;
            if (string.IsNullOrWhiteSpace(newName))
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, new InvalidOperationException(HbText.Get(HbKeys.Tree.Error.NameEmpty)));
                return;
            }

            if (newName.Length > 256)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, new InvalidOperationException(HbText.Get(HbKeys.Errors.Account.NameTooLong)));
                return;
            }

            var parentPath = AccountPropertyCommandHelper.GroupPath(tree, node);
            var root = AccountPropertyCommandHelper.FindRoot(tree, node);
            try
            {
                var updated = AccountPropertyCommandHelper.Clone(account);
                updated.Name = newName;
                target.AccountsService.UpdateAccountAsync(updated).GetAwaiter().GetResult();
                if (root is not null)
                {
                    root = AccountPropertyCommandHelper.RefreshTree(tree, root);
                }

                if (root is not null)
                {
                    AccountPropertyCommandHelper.RestoreGroupExpansion(tree, root, parentPath);
                }
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }

        private static bool IsHidden(string name) => HbComboBoxSearch.IsHiddenValue(name);
    }

    public sealed class EditCurrencyPropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.Edit);

        public override string ImageKey => HbIcons.Edit;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not CurrencyPropertyNode item)
            {
                return;
            }

            using var dialog = new CurrencyPropertyDialog(HbText.Get(HbKeys.Tree.Prompt.CurrencyTitle), item.Account.Name, item.Account.CurrencyCode);
            if (dialog.ShowDialog(tree as IWin32Window) != DialogResult.OK)
            {
                return;
            }

            var name = dialog.CurrencyName;
            var code = dialog.CurrencyCode;
            if (string.Equals(name, item.Account.Name, StringComparison.Ordinal)
                && string.Equals(code, item.Account.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var parentPath = AccountPropertyCommandHelper.GroupPath(tree, item);
            var root = AccountPropertyCommandHelper.FindRoot(tree, item);
            try
            {
                if (!AccountPropertyCommandHelper.IsValidName(name, out var error))
                {
                    throw new InvalidOperationException(error);
                }

                var updated = AccountPropertyCommandHelper.Clone(item.Account);
                updated.Name = name;
                updated.CurrencyCode = code;
                item.AccountsService.UpdateAccountAsync(updated).GetAwaiter().GetResult();
                if (root is not null)
                {
                    root = AccountPropertyCommandHelper.RefreshTree(tree, root);
                }

                if (root is not null)
                {
                    AccountPropertyCommandHelper.RestoreGroupExpansion(tree, root, parentPath);
                }
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    public sealed class DeleteAccountPropertyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.Delete);

        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            if (node is not AccountPropertyNode item)
            {
                return;
            }

            var owner = tree as IWin32Window;
            var text = HbText.Format(HbKeys.Tree.Command.DeleteConfirm, item.Account.Name);
            if (MessageBox.Show(owner, text, Name, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            var parentPath = AccountPropertyCommandHelper.GroupPath(tree, item);
            var root = AccountPropertyCommandHelper.FindRoot(tree, item);
            try
            {
                item.AccountsService.DeleteAccountAsync(item.Account.Id).GetAwaiter().GetResult();
                if (root is not null)
                {
                    root = AccountPropertyCommandHelper.RefreshTree(tree, root);
                }

                if (root is not null)
                {
                    AccountPropertyCommandHelper.RestoreGroupExpansion(tree, root, parentPath);
                }
            }
            catch (Exception ex)
            {
                AccountPropertyCommandHelper.ShowError(tree, Name, ex);
            }
        }
    }

    internal static class AccountPropertyCommandHelper
    {
        public static bool NameEquals(string? left, string? right)
            => string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);

        public static bool IsValidName(string? name, out string? error)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                error = HbText.Get(HbKeys.Tree.Error.EnterName);
                return false;
            }

            if (name.Length > 256)
            {
                error = HbText.Get(HbKeys.Errors.Account.NameTooLong);
                return false;
            }

            if (HbComboBoxSearch.IsHiddenValue(name))
            {
                error = HbText.Get(HbKeys.Tree.Error.NameStartsWithDot);
                return false;
            }

            error = null;
            return true;
        }

        public static string? PromptName(IHbTree tree, string title, string? initial = null)
        {
            var name = HbTextPromptDialog.Prompt(title, tree as IWin32Window, initial);
            if (name is null)
            {
                return null;
            }

            name = name.Trim();
            if (!IsValidName(name, out var error))
            {
                MessageBox.Show(tree as IWin32Window, error, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }

            return name;
        }

        public static void ShowError(IHbTree tree, string title, Exception ex)
        {
            MessageBox.Show(tree as IWin32Window, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        public static IReadOnlyList<Account> Load(IAccountsService accountsService)
            => accountsService.GetAccountsAsync().GetAwaiter().GetResult();

        public static Account Clone(Account account)
        {
            return new Account
            {
                Id = account.Id,
                Code = account.Code,
                Name = account.Name,
                Description = account.Description,
                Kind = account.Kind,
                ParentAccountId = account.ParentAccountId,
                Domain = account.Domain,
                CurrencyCode = account.CurrencyCode
            };
        }

        public static AccountPropertiesRootNode? FindRoot(IHbTree tree, IHbTreeNode node)
        {
            IHbTreeNode? current = node;
            while (current is not null)
            {
                if (current is AccountPropertiesRootNode root)
                {
                    return root;
                }

                current = tree.GetParent(current);
            }

            return null;
        }

        public static AccountPropertiesRootNode? RefreshTree(IHbTree tree, IHbTreeNode node)
        {
            var root = node as AccountPropertiesRootNode ?? FindRoot(tree, node);
            if (root is null)
            {
                return null;
            }

            tree.Refresh(root);
            if (root.HasChilds && tree.GetVisibleChildren(root).Count == 0)
            {
                tree.Expand(root);
            }

            return root;
        }

        public static object? GroupKey(IHbTreeNode? node)
        {
            return node switch
            {
                AccountPropertyNode accountNode => accountNode.Account.Id,
                AccountReadOnlyGroupPropertyNode groupNode => groupNode.Account.Id,
                LiabilityKindPropertyNode liabilityNode => liabilityNode.GroupCode,
                _ => null
            };
        }

        public static IReadOnlyList<object> BuildAccountPath(IReadOnlyList<Account> accounts, int accountId)
        {
            var byId = accounts.ToDictionary(a => a.Id);
            var ids = new List<int>();
            var visited = new HashSet<int>();
            int? currentId = accountId;
            while (currentId is int id && visited.Add(id) && byId.TryGetValue(id, out var account))
            {
                ids.Add(account.Id);
                currentId = account.ParentAccountId;
            }

            ids.Reverse();
            return ids.Cast<object>().ToList();
        }

        public static IReadOnlyList<object> GroupPath(IHbTree tree, IHbTreeNode node)
        {
            var keys = new List<object>();
            IHbTreeNode? current = node;
            while (current is not null && current is not AccountPropertiesRootNode)
            {
                var key = GroupKey(current);
                if (key is not null)
                {
                    keys.Add(key);
                }

                current = tree.GetParent(current);
            }

            keys.Reverse();
            return keys;
        }

        public static void RestoreGroupExpansion(IHbTree tree, AccountPropertiesRootNode root, IReadOnlyList<object> path)
        {
            if (path.Count == 0)
            {
                return;
            }

            if (root.HasChilds && tree.GetVisibleChildren(root).Count == 0)
            {
                tree.Expand(root);
            }

            IHbTreeNode? current = root;
            foreach (var key in path)
            {
                var target = tree.GetVisibleChildren(current).FirstOrDefault(n => MatchesGroup(n, key));
                if (target is null && current is AccountPropertiesRootNode && key is int accountId)
                {
                    var ungrouped = tree.GetVisibleChildren(current).OfType<UngroupedExpensesPropertyNode>().FirstOrDefault();
                    if (ungrouped is not null)
                    {
                        tree.Expand(ungrouped);
                        target = tree.GetVisibleChildren(ungrouped)
                            .FirstOrDefault(n => (n as AccountPropertyNode)?.Account.Id == accountId);
                    }
                }

                if (target is null)
                {
                    return;
                }

                tree.Expand(target);
                current = target;
            }

            if (current is not null)
            {
                tree.SelectNode(current);
            }
        }

        private static bool MatchesGroup(IHbTreeNode node, object key)
        {
            return key switch
            {
                int id => (node as AccountPropertyNode)?.Account.Id == id
                    || (node as AccountReadOnlyGroupPropertyNode)?.Account.Id == id,
                string code => (node as LiabilityKindPropertyNode)?.GroupCode == code,
                _ => false
            };
        }
    }
}

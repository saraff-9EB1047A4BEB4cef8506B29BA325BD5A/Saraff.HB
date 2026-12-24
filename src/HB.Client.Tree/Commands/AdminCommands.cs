using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Contracts;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Commands
{
    public sealed class CreateUserCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.CreateUser);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var admin = (node as AdminUsersNode)?.Admin ?? throw new InvalidOperationException();
            var name = HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.UserName));
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            var password = HbTextPromptDialog.PromptPassword(HbText.Get(HbKeys.Tree.Login.Password));
            if (string.IsNullOrEmpty(password))
            {
                return;
            }

            admin.CreateUserAsync(name, password).GetAwaiter().GetResult();
            tree.Refresh(node);
        }
    }

    public sealed class CreateGroupCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.CreateGroup);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var admin = (node as AdminGroupsNode)?.Admin ?? throw new InvalidOperationException();
            var name = HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.GroupName));
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            admin.CreateGroupAsync(name).GetAwaiter().GetResult();
            tree.Refresh(node);
        }
    }

    public sealed class ResetPasswordCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.ResetPassword);

        public override string ImageKey => HbIcons.PasswordReset;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var user = node as AdminUserNode ?? throw new InvalidOperationException();
            var password = HbTextPromptDialog.PromptPassword(HbText.Get(HbKeys.Tree.ChangePassword.New));
            if (string.IsNullOrEmpty(password))
            {
                return;
            }

            user.Admin.ResetPasswordAsync(user.SubjectId, password).GetAwaiter().GetResult();
        }
    }

    public sealed class RemoveSubjectCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Common.Delete);

        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var (admin, id) = node switch
            {
                AdminUserNode u => (u.Admin, u.SubjectId),
                AdminGroupNode g => (g.Admin, g.SubjectId),
                _ => throw new InvalidOperationException()
            };

            admin.RemoveSubjectAsync(id).GetAwaiter().GetResult();
            tree.Refresh(tree.GetParent(node) ?? node);
        }
    }

    public sealed class AddUserToGroupCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddToGroup);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var user = node as AdminUserNode ?? throw new InvalidOperationException();
            try
            {
                var groups = user.Admin.GetGroupsAsync().GetAwaiter().GetResult();
                var memberships = user.Admin.GetMembershipsAsync().GetAwaiter().GetResult();
                var existing = memberships
                    .Where(m => m.SubjectId == user.SubjectId)
                    .Select(m => m.GroupId)
                    .ToHashSet();
                var options = groups
                    .Where(g => !existing.Contains(g.Id))
                    .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new MembershipDialog.Option(g.Id, HbText.Format(HbKeys.Tree.Admin.GroupOption, g.Name)))
                    .ToList();
                if (options.Count == 0)
                {
                    MessageBox.Show(HbText.Get(HbKeys.Tree.Admin.NoGroups), HbText.Get(HbKeys.Tree.Admin.MembershipCaption), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                using var dialog = new MembershipDialog(HbText.Get(HbKeys.Tree.Admin.AddToGroupTitle), HbText.Get(HbKeys.Tree.Admin.GroupLabel), options);
                if (dialog.ShowDialog() != DialogResult.OK || dialog.SelectedId is not int groupId)
                {
                    return;
                }

                user.Admin.AddMembershipAsync(groupId, user.SubjectId).GetAwaiter().GetResult();
                MembershipCommandHelper.Refresh(tree, user);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Admin.MembershipCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public sealed class AddGroupMemberCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddMember);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var group = node as AdminGroupNode ?? throw new InvalidOperationException();
            try
            {
                var users = group.Admin.GetUsersAsync().GetAwaiter().GetResult();
                var groups = group.Admin.GetGroupsAsync().GetAwaiter().GetResult();
                var memberships = group.Admin.GetMembershipsAsync().GetAwaiter().GetResult();
                var existing = memberships
                    .Where(m => m.GroupId == group.SubjectId)
                    .Select(m => m.SubjectId)
                    .ToHashSet();
                var options = users
                    .Where(u => !existing.Contains(u.Id))
                    .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(u => new MembershipDialog.Option(u.Id, HbText.Format(HbKeys.Tree.Admin.UserOption, u.Name)))
                    .Concat(groups
                        .Where(g => g.Id != group.SubjectId
                            && !existing.Contains(g.Id)
                            && !MembershipCommandHelper.CreatesCycle(memberships, group.SubjectId, g.Id))
                        .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(g => new MembershipDialog.Option(g.Id, HbText.Format(HbKeys.Tree.Admin.GroupOption, g.Name))))
                    .ToList();
                if (options.Count == 0)
                {
                    MessageBox.Show(HbText.Get(HbKeys.Tree.Admin.NoMembers), HbText.Get(HbKeys.Tree.Admin.MembershipCaption), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                using var dialog = new MembershipDialog(HbText.Get(HbKeys.Tree.Admin.AddMemberTitle), HbText.Get(HbKeys.Tree.Admin.MemberLabel), options);
                if (dialog.ShowDialog() != DialogResult.OK || dialog.SelectedId is not int subjectId)
                {
                    return;
                }

                group.Admin.AddMembershipAsync(group.SubjectId, subjectId).GetAwaiter().GetResult();
                MembershipCommandHelper.Refresh(tree, group);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Admin.MembershipCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public sealed class RemoveMembershipCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.RemoveFromGroup);

        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var membership = node as AdminMembershipNode ?? throw new InvalidOperationException();
            var text = HbText.Format(HbKeys.Tree.Admin.RemoveMembershipConfirm, membership.SubjectName, membership.GroupName);
            if (MessageBox.Show(text, HbText.Get(HbKeys.Tree.Admin.MembershipCaption), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                membership.Admin.RemoveMembershipAsync(membership.MembershipId).GetAwaiter().GetResult();
                MembershipCommandHelper.Refresh(tree, membership);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Admin.MembershipCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class MembershipCommandHelper
    {
        public static bool CreatesCycle(IReadOnlyList<AdminMembershipDto> memberships, int groupId, int subjectId)
        {
            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(groupId);

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (!visited.Add(current))
                {
                    continue;
                }

                if (current == subjectId)
                {
                    return true;
                }

                foreach (var membership in memberships)
                {
                    if (membership.SubjectId == current)
                    {
                        queue.Enqueue(membership.GroupId);
                    }
                }
            }

            return false;
        }

        public static void Refresh(IHbTree tree, IHbTreeNode node)
        {
            var current = node;
            while (tree.GetParent(current) is { } parent)
            {
                if (parent is AdminNode)
                {
                    foreach (var section in tree.GetVisibleChildren(parent))
                    {
                        if (section is AdminUsersNode || section is AdminGroupsNode)
                        {
                            tree.Refresh(section);
                        }
                    }

                    return;
                }

                current = parent;
            }

            tree.Refresh(tree.GetParent(node) ?? node);
        }
    }

    public sealed class GrantAclCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.GrantAccess);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var aclNode = node as AdminAclNode ?? throw new InvalidOperationException();
            try
            {
                var admin = aclNode.Admin;
                var users = admin.GetUsersAsync().GetAwaiter().GetResult();
                var groups = admin.GetGroupsAsync().GetAwaiter().GetResult();
                var tablespaces = admin.GetTablespacesAsync().GetAwaiter().GetResult();
                var acl = admin.GetAclAsync().GetAwaiter().GetResult();

                var subjects = users.Select(u => new AclGrantDialog.SubjectOption(u.Id, u.Name, false))
                    .Concat(groups.Select(g => new AclGrantDialog.SubjectOption(g.Id, g.Name, true)))
                    .OrderBy(s => s.IsGroup)
                    .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var tablespaceOptions = tablespaces
                    .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(t => new AclGrantDialog.TablespaceOption(t.Id, t.Name))
                    .ToList();
                if (subjects.Count == 0 || tablespaceOptions.Count == 0)
                {
                    MessageBox.Show(HbText.Get(HbKeys.Tree.Admin.NoAclTargets), HbText.Get(HbKeys.Tree.Admin.AclCaption), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                using var dialog = new AclGrantDialog(subjects, tablespaceOptions);
                if (dialog.ShowDialog() != DialogResult.OK
                    || dialog.SelectedSubjectId is not int subjectId
                    || dialog.SelectedTablespaceId is not int tablespaceId)
                {
                    return;
                }

                if (acl.Any(a => a.SubjectId == subjectId && a.ObjectId == tablespaceId && a.Permissions != 0))
                {
                    MessageBox.Show(HbText.Get(HbKeys.Tree.Admin.AccessAlreadyGranted), HbText.Get(HbKeys.Tree.Admin.AclCaption), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                admin.GrantAclAsync(subjectId, tablespaceId, (int)AclPermission.Use).GetAwaiter().GetResult();
                tree.Refresh(node);
                tree.Expand(node);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Admin.AclCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public sealed class RevokeAclCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.RevokeAccess);

        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var entry = node as AdminAclEntryNode ?? throw new InvalidOperationException();
            var text = HbText.Format(HbKeys.Tree.Admin.RevokeAccessConfirm, entry.Subject, entry.Tablespace);
            if (MessageBox.Show(text, HbText.Get(HbKeys.Tree.Admin.AclCaption), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                entry.Admin.RevokeAclAsync(entry.EntryId).GetAwaiter().GetResult();
                tree.Refresh(tree.GetParent(node) ?? node);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Admin.AclCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public sealed class CreateTablespaceCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.CreateTablespace);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var admin = (node as AdminTablespacesNode)?.Admin ?? throw new InvalidOperationException();
            var name = HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.TablespaceName));
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            admin.CreateTablespaceAsync(name).GetAwaiter().GetResult();
            tree.Refresh(node);
        }
    }

    public sealed class DeleteTablespaceCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Common.Delete);

        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            IHbAdminService admin;
            int id;
            string name;
            var context = (node as HbTreeNode)?.Context;
            try
            {
                switch (node)
                {
                    case AdminTablespaceInfoNode info:
                        admin = info.Admin;
                        id = info.TablespaceId;
                        name = info.TablespaceName;
                        break;
                    case TablespaceNode tablespaceNode:
                        name = tablespaceNode.TablespaceName;
                        admin = ResolveAdminService(tablespaceNode.Context)
                            ?? throw new HbException(HbText.Get(HbKeys.Tree.Error.AdministrationUnavailable));
                        var match = admin.GetTablespacesAsync().GetAwaiter().GetResult()
                            .FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
                        if (match is null)
                        {
                            context?.RemoveTablespace(name);
                            RefreshTablespaceSections(tree, node);
                            return;
                        }

                        id = match.Id;
                        break;
                    default:
                        throw new InvalidOperationException();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Admin.TablespacesCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var text = HbText.Format(HbKeys.Tree.Admin.DeleteTablespaceConfirm, name);
            if (MessageBox.Show(text, HbText.Get(HbKeys.Tree.Admin.TablespacesCaption), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                admin.DeleteTablespaceAsync(id).GetAwaiter().GetResult();
                context?.RemoveTablespace(name);
                RefreshTablespaceSections(tree, node);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Admin.TablespacesCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static IHbAdminService? ResolveAdminService(HbTreeContext? context)
        {
            if (context is null)
            {
                return null;
            }

            try
            {
                if (context.Tablespaces.Count > 0)
                {
                    var session = context.GetSession(context.Tablespaces[0]);
                    if (session.GetService(typeof(IHbAdminService)) is IHbAdminService sessionAdmin)
                    {
                        return sessionAdmin;
                    }
                }
            }
            catch
            {
            }

            try
            {
                return context.Factory.GetSystemService(typeof(IHbAdminService)) as IHbAdminService;
            }
            catch
            {
                return null;
            }
        }

        private static void RefreshTablespaceSections(IHbTree tree, IHbTreeNode node)
        {
            var parent = tree.GetParent(node);
            if (parent is not null)
            {
                tree.Refresh(parent);
            }

            var root = node;
            while (tree.GetParent(root) is { } current)
            {
                root = current;
            }

            foreach (var section in tree.GetVisibleChildren(root))
            {
                if (section is TablespacesNode && !ReferenceEquals(section, parent))
                {
                    tree.Refresh(section);
                }
                else if (section is AdminNode)
                {
                    foreach (var adminSection in tree.GetVisibleChildren(section))
                    {
                        if ((adminSection is AdminTablespacesNode || adminSection is AdminAclNode)
                            && !ReferenceEquals(adminSection, parent))
                        {
                            tree.Refresh(adminSection);
                        }
                    }
                }
            }
        }
    }

    public sealed class ToggleProviderCommand : HbTreeNodeCommand
    {
        private readonly string _name;
        private readonly bool _enabled;

        public ToggleProviderCommand(string name, bool enabled)
        {
            _name = name;
            _enabled = enabled;
        }

        public override string Name => _enabled ? HbText.Get(HbKeys.Tree.Command.Disable) : HbText.Get(HbKeys.Tree.Command.Enable);

        public override string ImageKey => _enabled ? HbIcons.Disable : HbIcons.Enable;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var service = CurrencySettingsHelper.SettingsService((node as HbTreeNode)?.Context);
            if (service is null)
            {
                return;
            }

            var settings = service.Load();
            settings.DisabledProviders.RemoveAll(p => string.Equals(p, _name, StringComparison.OrdinalIgnoreCase));
            if (_enabled)
            {
                settings.DisabledProviders.Add(_name);
            }

            service.Save(settings);
            tree.Refresh(tree.GetParent(node) ?? node);
        }
    }

    public sealed class ToggleCurrencyCommand : HbTreeNodeCommand
    {
        private readonly string _providerName;
        private readonly string _code;
        private readonly bool _enabled;

        public ToggleCurrencyCommand(string providerName, string code, bool enabled)
        {
            _providerName = providerName;
            _code = code;
            _enabled = enabled;
        }

        public override string Name => _enabled ? HbText.Get(HbKeys.Tree.Command.Disable) : HbText.Get(HbKeys.Tree.Command.Enable);

        public override string ImageKey => _enabled ? HbIcons.Disable : HbIcons.Enable;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var service = CurrencySettingsHelper.SettingsService((node as HbTreeNode)?.Context);
            if (service is null)
            {
                return;
            }

            var settings = service.Load();
            var disabled = settings.DisabledCurrenciesByProvider.TryGetValue(_providerName, out var list)
                ? list
                : new List<string>();

            disabled.RemoveAll(c => string.Equals(c, _code, StringComparison.OrdinalIgnoreCase));
            if (_enabled)
            {
                disabled.Add(_code);
            }

            settings.DisabledCurrenciesByProvider[_providerName] = disabled;
            service.Save(settings);
            tree.Refresh(tree.GetParent(node) ?? node);
        }
    }

    public sealed class EnableAllCurrenciesCommand : HbTreeNodeCommand
    {
        private readonly string _providerName;

        public EnableAllCurrenciesCommand(string providerName)
        {
            _providerName = providerName;
        }

        public override string Name => HbText.Get(HbKeys.Tree.Command.EnableAll);

        public override string ImageKey => HbIcons.Enable;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var service = CurrencySettingsHelper.SettingsService((node as HbTreeNode)?.Context);
            if (service is null)
            {
                return;
            }

            var settings = service.Load();
            settings.DisabledCurrenciesByProvider[_providerName] = new List<string>();
            service.Save(settings);
            tree.Refresh(node);
        }
    }

    public sealed class DisableAllCurrenciesCommand : HbTreeNodeCommand
    {
        private readonly string _providerName;

        public DisableAllCurrenciesCommand(string providerName)
        {
            _providerName = providerName;
        }

        public override string Name => HbText.Get(HbKeys.Tree.Command.DisableAll);

        public override string ImageKey => HbIcons.Disable;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var service = CurrencySettingsHelper.SettingsService((node as HbTreeNode)?.Context);
            var catalog = CurrencySettingsHelper.Catalog((node as HbTreeNode)?.Context);
            var provider = catalog?.Providers.FirstOrDefault(p => p.Name == _providerName);
            if (service is null || provider is null)
            {
                return;
            }

            var all = CurrencySettingsHelper.ProviderCurrencies(provider);
            var settings = service.Load();
            settings.DisabledCurrenciesByProvider[_providerName] = all.ToList();
            service.Save(settings);
            tree.Refresh(node);
        }
    }

    public sealed class CreateBaseCurrencyCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.SetBaseCurrency);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var context = (node as HbTreeNode)?.Context ?? throw new InvalidOperationException();
            var tablespace = context.Tablespaces.FirstOrDefault();
            if (tablespace is null)
            {
                return;
            }

            var session = context.GetSession(tablespace);
            var accountsService = session.GetService<IAccountsService>();

            var code = HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.SubAccountCode));
            if (string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            code = code.Trim();
            if (!code.StartsWith("1.", StringComparison.Ordinal))
            {
                MessageBox.Show(HbText.Get(HbKeys.Tree.Error.SubAccountCodePrefix), HbText.Get(HbKeys.Tree.Admin.BaseCurrencyCaption), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var currency = HbTextPromptDialog.Prompt(HbText.Format(HbKeys.Tree.Prompt.CurrencyCode, "BYN"));
            if (string.IsNullOrWhiteSpace(currency))
            {
                return;
            }

            currency = currency.Trim();
            var accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
            var baseAccount = accounts.FirstOrDefault(a => a.Code == "1");
            if (baseAccount is null)
            {
                return;
            }

            accountsService.AddAccountAsync(new Account
            {
                Code = code,
                Name = currency,
                Kind = AccountKind.Article,
                Domain = AccountDomain.Currency,
                ParentAccountId = baseAccount.Id,
                CurrencyCode = currency
            }).GetAwaiter().GetResult();

            tree.Refresh(node);
        }
    }
}

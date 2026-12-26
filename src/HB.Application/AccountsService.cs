using System.ComponentModel;
using HB.Abstracts;
using HB.Contracts;
using HB.Domain;
using HB.Localization;

namespace HB.Application
{
    [HbProxyRequired]
    public sealed class AccountsService : Component, IAccountsService
    {
        private const int AddAccountMaxAttempts = 8;
        private readonly IAccountsRepository _accounts;
        private readonly IHbDataChangeNotifier _notifier;

        [HbServiceRequired]
        public AccountsService(IAccountsRepository accounts, IPermissionService permissions, IHbDataChangeNotifier notifier)
        {
            _accounts = accounts;
            _notifier = notifier;
        }

        public Task<IReadOnlyList<Account>> GetAccountsAsync()
        {
            return _accounts.GetAllAsync();
        }

        public async Task<int> AddAccountAsync(Account account)
        {
            Account.Validate(account);
            if (IsExpenseArticle(account) && account.ParentAccountId is int parentId)
            {
                var all = await _accounts.GetAllAsync().ConfigureAwait(false);
                ValidateExpenseArticleParent(all, parentId);
            }

            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    var id = await _accounts.AddAsync(account).ConfigureAwait(false);
                    _notifier.Notify(HbDataChangeKind.Accounts);
                    return id;
                }
                catch (AccountCodeConflictException)
                {
                    if (!CanRefreshExpenseCode(account) || attempt >= AddAccountMaxAttempts - 1)
                    {
                        throw new HbException(HbText.Get(HbKeys.Errors.Account.CodeConflict));
                    }

                    var all = await _accounts.GetAllAsync().ConfigureAwait(false);
                    if (IsExpenseArticle(account))
                    {
                        var parent = ValidateExpenseArticleParent(all, account.ParentAccountId!.Value);
                        account.Code = ExpenseAccountCodes.NextArticleCode(all, parent);
                    }
                    else
                    {
                        account.Code = ExpenseAccountCodes.NextGroupCode(all);
                    }
                }
            }
        }

        private static bool IsExpenseArticle(Account account)
            => account.Domain == AccountDomain.Expense && account.Kind == AccountKind.Article;

        private static bool CanRefreshExpenseCode(Account account)
            => account.Domain == AccountDomain.Expense
                && ((account.Kind == AccountKind.Group && ExpenseAccountCodes.IsKindCode(account.Code))
                    || (account.Kind == AccountKind.Article && account.ParentAccountId is not null));

        private static Account ValidateExpenseArticleParent(IReadOnlyList<Account> all, int parentId)
        {
            var parent = all.FirstOrDefault(a => a.Id == parentId);
            if (parent is null || !ExpenseAccountCodes.IsKindGroup(parent))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.ExpenseKindGroupRequired));
            }

            return parent;
        }

        public Task<Account?> GetAccountAsync(int id)
        {
            return _accounts.GetByIdAsync(id);
        }

        public async Task UpdateAccountAsync(Account account)
        {
            Account.Validate(account);
            account.Name = account.Name.Trim();
            if (account.Name.Length > 256)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.NameTooLong));
            }

            account.Description ??= string.Empty;
            var existing = await _accounts.GetByIdAsync(account.Id).ConfigureAwait(false)
                ?? throw new HbException(HbText.Get(HbKeys.Errors.Account.NotFound));

            if (!string.Equals(account.Code, existing.Code, StringComparison.Ordinal)
                || account.Kind != existing.Kind
                || account.Domain != existing.Domain
                || account.ParentAccountId != existing.ParentAccountId)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.Immutable));
            }

            var all = await _accounts.GetAllAsync().ConfigureAwait(false);
            if (!string.Equals(account.Name, existing.Name, StringComparison.Ordinal)
                && all.Any(a => a.Id != account.Id && HasDuplicateName(a, account)))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.DuplicateName));
            }

            if (account.Domain == AccountDomain.Currency && account.Kind == AccountKind.Article)
            {
                var code = string.IsNullOrWhiteSpace(account.CurrencyCode)
                    ? null
                    : account.CurrencyCode.Trim().ToUpperInvariant();
                if (code is not null && (code.Length != 3 || !code.All(char.IsAsciiLetterUpper)))
                {
                    throw new HbException(HbText.Get(HbKeys.Errors.Account.CurrencyCodeFormat));
                }

                if (!string.Equals(code, existing.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                {
                    if (code is null)
                    {
                        throw new HbException(HbText.Get(HbKeys.Errors.Account.CurrencyCodeRequired));
                    }

                    if (all.Any(a => a.Id != account.Id
                        && a.Domain == AccountDomain.Currency
                        && a.Kind == AccountKind.Article
                        && string.Equals(a.CurrencyCode, code, StringComparison.OrdinalIgnoreCase)))
                    {
                        throw new HbException(HbText.Get(HbKeys.Errors.Account.CurrencyCodeDuplicate));
                    }

                    if (await _accounts.IsReferencedAsync(account.Id).ConfigureAwait(false))
                    {
                        throw new HbException(HbText.Get(HbKeys.Errors.Account.CurrencyCodeInUse));
                    }
                }

                account.CurrencyCode = code;
            }

            await _accounts.UpdateAsync(account).ConfigureAwait(false);
            _notifier.Notify(HbDataChangeKind.Accounts);
        }

        public async Task DeleteAccountAsync(int id)
        {
            var existing = await _accounts.GetByIdAsync(id).ConfigureAwait(false)
                ?? throw new HbException(HbText.Get(HbKeys.Errors.Account.NotFound));
            var all = await _accounts.GetAllAsync().ConfigureAwait(false);
            if (all.Any(a => a.ParentAccountId == existing.Id))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.DeleteHasChildren));
            }

            if (await _accounts.IsReferencedAsync(id).ConfigureAwait(false))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.DeleteInUse));
            }

            await _accounts.DeleteAsync(id).ConfigureAwait(false);
            _notifier.Notify(HbDataChangeKind.Accounts);
        }

        public async Task<int> MergeExpenseArticlesAsync(int sourceAccountId, int destinationAccountId)
        {
            if (sourceAccountId == destinationAccountId)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MergeSelf));
            }

            var source = await _accounts.GetByIdAsync(sourceAccountId).ConfigureAwait(false)
                ?? throw new HbException(HbText.Get(HbKeys.Errors.Account.NotFound));
            var destination = await _accounts.GetByIdAsync(destinationAccountId).ConfigureAwait(false)
                ?? throw new HbException(HbText.Get(HbKeys.Errors.Account.NotFound));

            if (source.Domain != AccountDomain.Expense || source.Kind != AccountKind.Article
                || destination.Domain != AccountDomain.Expense || destination.Kind != AccountKind.Article)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MergeOnlyExpense));
            }

            var all = await _accounts.GetAllAsync().ConfigureAwait(false);
            if (all.Any(a => a.ParentAccountId == sourceAccountId))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MergeHasChildren));
            }

            var usage = await _accounts.GetUsageAsync(sourceAccountId).ConfigureAwait(false);
            if (usage.DebitTransactions > 0)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MergeUsedAsDebit));
            }

            if (usage.DepositProfits > 0)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MergeUsedInDepositProfits));
            }

            if (await _accounts.HasTransactionPairAsync(destinationAccountId, sourceAccountId).ConfigureAwait(false))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MergePairExists));
            }

            var updated = await _accounts.MergeExpenseArticleAsync(sourceAccountId, destinationAccountId).ConfigureAwait(false);
            _notifier.Notify(HbDataChangeKind.Accounts);
            _notifier.Notify(HbDataChangeKind.Transactions);
            return updated;
        }

        public async Task MoveExpenseArticleAsync(int articleAccountId, int targetGroupId)
        {
            var all = await _accounts.GetAllAsync().ConfigureAwait(false);
            var article = all.FirstOrDefault(a => a.Id == articleAccountId)
                ?? throw new HbException(HbText.Get(HbKeys.Errors.Account.NotFound));
            var target = all.FirstOrDefault(a => a.Id == targetGroupId)
                ?? throw new HbException(HbText.Get(HbKeys.Errors.GroupNotFound));

            if (article.Domain != AccountDomain.Expense || article.Kind != AccountKind.Article)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MoveOnlyExpense));
            }

            if (target.Domain != AccountDomain.Expense || target.Kind != AccountKind.Group)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MoveTargetNotGroup));
            }

            if (!ExpenseAccountCodes.IsKindGroup(target))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.ExpenseKindGroupRequired));
            }

            if (article.ParentAccountId == targetGroupId)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MoveSameGroup));
            }

            var byId = all.ToDictionary(a => a.Id);
            var visited = new HashSet<int>();
            int? currentId = target.ParentAccountId;
            while (currentId is int id && visited.Add(id))
            {
                if (id == article.Id)
                {
                    throw new HbException(HbText.Get(HbKeys.Errors.Account.MoveIntoChild));
                }

                currentId = byId.TryGetValue(id, out var current) ? current.ParentAccountId : null;
            }

            if (all.Any(a => a.Id != article.Id
                && a.Domain == AccountDomain.Expense
                && a.Kind == AccountKind.Article
                && a.ParentAccountId == target.Id
                && NameEquals(a.Name, article.Name)))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MoveDuplicateName));
            }

            var code = ExpenseAccountCodes.NextArticleCode(all, target);
            if (all.Any(a => a.Id != article.Id && string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase)))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Account.MoveNoFreeCode));
            }

            article.ParentAccountId = target.Id;
            article.Code = code;
            Account.Validate(article);
            await _accounts.UpdateAsync(article).ConfigureAwait(false);
            _notifier.Notify(HbDataChangeKind.Accounts);
        }

        private static bool NameEquals(string? left, string? right)
            => string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);

        private static bool HasDuplicateName(Account candidate, Account target)
        {
            if (candidate.Domain != target.Domain || candidate.Kind != target.Kind)
            {
                return false;
            }

            if (!string.Equals(candidate.Name, target.Name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (target.Kind == AccountKind.Group || target.Domain == AccountDomain.Currency)
            {
                return true;
            }

            if (target.Domain == AccountDomain.Liability)
            {
                var candidateGroup = LiabilityGroupCode(candidate.Code);
                var targetGroup = LiabilityGroupCode(target.Code);
                if (candidateGroup is not null || targetGroup is not null)
                {
                    return string.Equals(candidateGroup, targetGroup, StringComparison.Ordinal);
                }
            }

            return candidate.ParentAccountId == target.ParentAccountId;
        }

        private static string? LiabilityGroupCode(string code)
        {
            if (code.StartsWith("6.", StringComparison.Ordinal))
            {
                return "6";
            }

            if (code.StartsWith("7.", StringComparison.Ordinal))
            {
                return "7";
            }

            return null;
        }
    }
}

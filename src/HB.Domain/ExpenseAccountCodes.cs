namespace HB.Domain
{
    public static class ExpenseAccountCodes
    {
        public const string RootCode = "20";

        public const string KindPrefix = RootCode + ".";

        public static bool IsKindCode(string? code)
            => !string.IsNullOrWhiteSpace(code)
                && code.StartsWith(KindPrefix, StringComparison.OrdinalIgnoreCase);

        public static bool IsKindGroup(Account account)
            => account.Domain == AccountDomain.Expense
                && account.Kind == AccountKind.Group
                && IsKindCode(account.Code);

        public static string NextGroupCode(IReadOnlyList<Account> accounts)
        {
            int max = 0;
            foreach (var account in accounts)
            {
                if (!IsKindCode(account.Code))
                {
                    continue;
                }

                var rest = account.Code.Substring(KindPrefix.Length);
                int dot = rest.IndexOf('.');
                var segment = dot >= 0 ? rest[..dot] : rest;
                if (int.TryParse(segment, out var n) && n > max)
                {
                    max = n;
                }
            }

            string code;
            do
            {
                max++;
                code = KindPrefix + max;
            }
            while (accounts.Any(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase)));

            return code;
        }

        public static string NextArticleCode(IReadOnlyList<Account> accounts, Account group)
        {
            int max = 0;
            var prefix = group.Code + ".";
            foreach (var account in accounts)
            {
                if (account.ParentAccountId == group.Id && account.Code.StartsWith(prefix, StringComparison.Ordinal))
                {
                    var suffix = account.Code.Substring(prefix.Length);
                    if (int.TryParse(suffix, out var n) && n > max)
                    {
                        max = n;
                    }
                }
            }

            string code;
            do
            {
                max++;
                code = prefix + max;
            }
            while (accounts.Any(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase)));

            return code;
        }
    }
}

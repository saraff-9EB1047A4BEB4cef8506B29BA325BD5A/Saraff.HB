namespace HB.Domain
{
    public static class ExpenseAccountCodes
    {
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

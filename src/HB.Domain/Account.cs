namespace HB.Domain
{
    public sealed class Account
    {
        public int Id { get; set; }

        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public AccountKind Kind { get; set; }

        public int? ParentAccountId { get; set; }

        public AccountDomain Domain { get; set; }

        public string? CurrencyCode { get; set; }

        public static void Validate(Account account)
        {
            ArgumentNullException.ThrowIfNull(account);

            if (string.IsNullOrWhiteSpace(account.Code))
            {
                throw new ArgumentException("Account code must not be empty.", nameof(account));
            }

            if (string.IsNullOrWhiteSpace(account.Name))
            {
                throw new ArgumentException("Account name must not be empty.", nameof(account));
            }
        }
    }
}

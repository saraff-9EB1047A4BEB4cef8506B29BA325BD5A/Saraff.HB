namespace HB.Import
{
    public sealed record LegacyUser(int Id, string Name, int Type, string? Password);

    public sealed record LegacyMembership(int GranteeId, int PrivilegeId);

    public sealed record LegacyAccount(int Id, string Code, string Name, bool IsGroup);

    public sealed record LegacyTransaction(DateTime Date, string Debit, string Credit, decimal Amount, decimal Quantity);

    public sealed record LegacyDepositProfit(DateTime Date, string DepositId, string CurrencyId, decimal Amount);
}

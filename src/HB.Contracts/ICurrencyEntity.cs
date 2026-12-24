namespace HB.Contracts
{
    public interface ICurrencyEntity
    {
        int Id { get; }
        string QuotName { get; }
        string QuotNameEn { get; }
        int Scale { get; }
        string Code { get; }
        string Abbreviation { get; }
        string Name { get; }
        string NameEn { get; }
        int ParentId { get; }
    }
}

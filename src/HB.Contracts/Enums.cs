namespace HB.Contracts
{
    public enum LiabilityOperation
    {
        Debt = 1,
        Credit = 2
    }

    public enum HbOlapDetailLevel
    {
        Year = 1,
        Quarter = 2,
        Month = 3
    }

    public enum HbOlapConsolidationFunction
    {
        Max = 1,
        Min = 2,
        Sum = 3,
        Avg = 4,
        Count = 5
    }
}

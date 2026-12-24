namespace HB.Domain
{
    public enum OperationKind
    {
        None = 0,
        Purchase = 1,
        Sale = 2,
        DepositTopUp = 3,
        DepositInterest = 4,
        DepositWithdrawal = 5,
        Payable = 6,
        PayableRepayment = 7,
        Receivable = 8,
        ReceivableRepayment = 9,
        Conversion = 10,
        Denomination = 11
    }
}

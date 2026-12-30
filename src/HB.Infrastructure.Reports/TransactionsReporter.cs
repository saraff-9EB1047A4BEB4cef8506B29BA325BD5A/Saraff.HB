using System.Globalization;
using HB.Application;
using HB.Contracts;
using HB.Domain;
using HB.Localization;

namespace HB.Infrastructure.Reports;

public sealed class TransactionsReporter : IHbReporter
{
    private readonly Lazy<Node> _root;

    public TransactionsReporter(IAccountsRepository accounts, ITransactionsRepository transactions, DateTime? start, DateTime? end)
    {
        _root = new(() => Build(accounts.GetAllAsync().GetAwaiter().GetResult(),
            transactions.GetAllAsync().GetAwaiter().GetResult(), start, end));
    }

    public IReadOnlyList<ReportNodeDto> GetReportNodes(string? path)
    {
        var node = _root.Value;
        if (!string.IsNullOrEmpty(path))
            foreach (var key in path.Split('/'))
                if (!node.Children.TryGetValue(key, out node) || !node.Visible) return Array.Empty<ReportNodeDto>();

        var children = node.Children.Values.Where(n => n.Visible);
        if (node.Children.Values.Any(n => n.IsDay))
            children = children.OrderBy(n => n.Name, StringComparer.Ordinal);
        else if (node.SortBySumDescending)
            children = children.OrderByDescending(n => n.Sum ?? 0m).ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase);

        return children
            .Select(n => new ReportNodeDto { Name = n.Name, Path = n.Path, Sum = n.Sum,
                HasChildren = n.Children.Values.Any(child => child.Visible) }).ToArray();
    }

    private sealed class Node(string name, string path)
    {
        public string Name { get; } = name;
        public string Path { get; } = path;
        public decimal? Sum { get; private set; }
        public bool SortBySumDescending { get; set; }
        public bool IsDay { get; set; }
        public Dictionary<string, Node> Children { get; } = new(StringComparer.Ordinal);
        private bool _remainder;
        public bool Visible => !_remainder || decimal.Round(Sum.GetValueOrDefault(), 2) != 0 || Children.Values.Any(n => n.Visible);

        public Node Child(string key, string label, decimal? value = null, bool remainder = false)
        {
            if (!Children.TryGetValue(key, out var child))
                Children.Add(key, child = new(label, Path.Length == 0 ? key : Path + "/" + key));
            if (value.HasValue) child.Sum = child.Sum.GetValueOrDefault() + value.Value;
            child._remainder = remainder;
            return child;
        }

        public Node Day(string day, decimal value)
        {
            var child = Child(day, day, value);
            child.IsDay = true;
            return child;
        }

        public Node Account(Account a, decimal value, bool remainder = false)
        {
            var child = Child(a.Id.ToString(CultureInfo.InvariantCulture),
                a.Domain == AccountDomain.Currency && !string.IsNullOrWhiteSpace(a.CurrencyCode) ? a.CurrencyCode : a.Name,
                value, remainder);
            if (a.Domain == AccountDomain.Currency || a.Kind == AccountKind.Group) child.SortBySumDescending = true;
            return child;
        }
    }

    private static Node Build(IReadOnlyList<Account> accounts, IReadOnlyList<Transaction> transactions, DateTime? start, DateTime? end)
    {
        var byId = accounts.ToDictionary(a => a.Id);
        var root = new Node("", "");
        var expenses = root.Child("expenses", HbText.Get(HbKeys.Reports.Tree.Expenses));
        var profits = root.Child("profits", HbText.Get(HbKeys.Reports.Tree.Profits));
        var currency = root.Child("currency", HbText.Get(HbKeys.Reports.Tree.Currency));
        var buy = currency.Child("buy", HbText.Get(HbKeys.Reports.Tree.Buy));
        var sell = currency.Child("sell", HbText.Get(HbKeys.Reports.Tree.Sell));
        var denomination = currency.Child("denomination", HbText.Get(HbKeys.Reports.Tree.Denomination));
        var denominationOut = denomination.Child("out", HbText.Get(HbKeys.Reports.Tree.DenominationOut));
        var denominationIn = denomination.Child("in", HbText.Get(HbKeys.Reports.Tree.DenominationIn));
        var deposits = root.Child("deposits", HbText.Get(HbKeys.Reports.Tree.Deposits));
        var topUp = deposits.Child("inc", HbText.Get(HbKeys.Reports.Tree.DepositTopUp));
        var withdrawal = deposits.Child("dec", HbText.Get(HbKeys.Reports.Tree.DepositWithdrawal));
        var balance = deposits.Child("balance", HbText.Get(HbKeys.Reports.Tree.DepositBalance));
        var interest = deposits.Child("percent", HbText.Get(HbKeys.Reports.Tree.DepositInterest));
        var depositEnd = deposits.Child("remainder", HbText.Get(HbKeys.Reports.Tree.Remainder));
        var liabilities = root.Child("liabilities", HbText.Get(HbKeys.Reports.Tree.Liabilities));
        var receivable = liabilities.Child("receivable", HbText.Get(HbKeys.Reports.Tree.Receivable));
        var received = liabilities.Child("receivable-repayment", HbText.Get(HbKeys.Reports.Tree.ReceivableRepayment));
        var payable = liabilities.Child("payable", HbText.Get(HbKeys.Reports.Tree.Payable));
        var paid = liabilities.Child("payable-repayment", HbText.Get(HbKeys.Reports.Tree.PayableRepayment));
        var liabilityEnd = liabilities.Child("remainder", HbText.Get(HbKeys.Reports.Tree.Remainder));
        var debtEnd = liabilityEnd.Child("receivable", HbText.Get(HbKeys.Reports.Tree.ReceivableEnd));
        var creditEnd = liabilityEnd.Child("payable", HbText.Get(HbKeys.Reports.Tree.PayableEnd));

        var from = ReportPeriod.Normalize(start);
        var to = ReportPeriod.Normalize(end);
        foreach (var t in transactions.OrderBy(t => t.Date).ThenBy(t => t.Id))
        {
            var afterEnd = to is DateTime until && t.Date.Date > until;
            if (afterEnd || !byId.TryGetValue(t.DebitAccountId, out var debit) ||
                !byId.TryGetValue(t.CreditAccountId, out var credit)) continue;

            var inPeriod = !from.HasValue || t.Date.Date >= from.Value;
            var day = t.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var amount = t.Amount;
            var kind = t.OperationKind;
            if (kind == OperationKind.None && inPeriod)
            {
                if (debit.Domain == AccountDomain.Currency && credit.Domain == AccountDomain.Expense)
                {
                    var c = expenses.Account(debit, amount);
                    var group = credit.ParentAccountId is int id && byId.TryGetValue(id, out var parent)
                        ? c.Account(parent, amount) : c.Child("ungrouped", HbText.Get(HbKeys.Reports.Tree.Ungrouped), amount);
                    group.SortBySumDescending = true;
                    group.Account(credit, amount).Day(day, amount);
                }
                else if (debit.Domain == AccountDomain.Profit && credit.Domain == AccountDomain.Currency)
                    profits.Account(credit, amount).Account(debit, amount).Day(day, amount);
            }
            else if (debit.Domain == AccountDomain.Currency && credit.Domain == AccountDomain.Currency && inPeriod)
            {
                var amounts = t.GetAccountAmounts();
                if (kind == OperationKind.Denomination)
                {
                    denominationOut.Account(debit, amounts.Debit).Day(day, amounts.Debit);
                    denominationIn.Account(credit, amounts.Credit).Day(day, amounts.Credit);
                }
                else
                {
                    if (kind is OperationKind.Purchase or OperationKind.Conversion)
                        buy.Account(credit, amounts.Credit).Day(day, amounts.Credit);
                    if (kind is OperationKind.Sale or OperationKind.Conversion)
                        sell.Account(debit, amounts.Debit).Day(day, amounts.Debit);
                }
            }
            else
            {
                var currencyDebit = kind is OperationKind.DepositTopUp or OperationKind.DepositInterest
                    or OperationKind.Receivable or OperationKind.PayableRepayment;
                var cash = currencyDebit ? debit : credit;
                var other = currencyDebit ? credit : debit;
                if (cash.Domain != AccountDomain.Currency) continue;

                void Post(Node branch, decimal value, bool remainder = false)
                {
                    if (!remainder && !inPeriod) return;
                    var account = branch.Account(cash, value, remainder).Account(other, value, remainder);
                    if (!remainder) account.Day(day, value);
                }

                if (other.Domain == AccountDomain.Deposit && kind is OperationKind.DepositTopUp or OperationKind.DepositWithdrawal or OperationKind.DepositInterest)
                {
                    var net = kind == OperationKind.DepositWithdrawal ? -amount : amount;
                    Post(kind == OperationKind.DepositTopUp ? topUp : kind == OperationKind.DepositWithdrawal ? withdrawal : interest, amount);
                    if (kind != OperationKind.DepositInterest) Post(balance, net);
                    Post(depositEnd, net, true);
                }
                else if (other.Domain == AccountDomain.Liability)
                {
                    switch (kind)
                    {
                        case OperationKind.Receivable: Post(receivable, amount); Post(debtEnd, amount, true); break;
                        case OperationKind.ReceivableRepayment: Post(received, amount); Post(debtEnd, -amount, true); break;
                        case OperationKind.Payable: Post(payable, amount); Post(creditEnd, amount, true); break;
                        case OperationKind.PayableRepayment: Post(paid, amount); Post(creditEnd, -amount, true); break;
                    }
                }
            }
        }
        return root;
    }

    public void Dispose() { }
}

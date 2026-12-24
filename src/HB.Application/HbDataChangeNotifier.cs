using System.ComponentModel;

namespace HB.Application
{
    public enum HbDataChangeKind
    {
        Transactions = 1,
        Accounts = 2
    }

    public sealed class HbDataChangeEventArgs : EventArgs
    {
        public HbDataChangeEventArgs(HbDataChangeKind kind) { Kind = kind; }
        public HbDataChangeKind Kind { get; }
    }

    public interface IHbDataChangeNotifier
    {
        event EventHandler<HbDataChangeEventArgs> Changed;
        void Notify(HbDataChangeKind kind);
    }

    public sealed class HbDataChangeNotifier : Component, IHbDataChangeNotifier
    {
        public event EventHandler<HbDataChangeEventArgs>? Changed;
        public void Notify(HbDataChangeKind kind) => Changed?.Invoke(this, new HbDataChangeEventArgs(kind));
    }
}

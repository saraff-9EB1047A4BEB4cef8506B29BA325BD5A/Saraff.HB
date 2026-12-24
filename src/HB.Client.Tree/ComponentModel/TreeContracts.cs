using HB.Application;
using HB.Contracts;

namespace HB.Client.Tree.ComponentModel
{
    public interface IHbTreeNode
    {
        string ImageKey { get; }
        string? ValueImageKey { get; }
        string Name { get; }
        string? Value { get; }
        string? Comment { get; }
        bool HasChilds { get; }
        IEnumerable<IHbTreeNode> GetChildren();
        IEnumerable<HbTreeNodeCommand> Commands { get; }
        void Invoke();
    }

    public interface IHbTree
    {
        void Refresh(IHbTreeNode node);
        void Expand(IHbTreeNode node);
        void Collapse(IHbTreeNode node);

        IHbTreeNode? GetParent(IHbTreeNode node);
        IReadOnlyList<IHbTreeNode> GetVisibleChildren(IHbTreeNode node);
        string GetPath(IHbTreeNode node);

        IHbTreeNode? SelectedNode { get; }
        void SelectNode(IHbTreeNode node);
        bool CanOpenInNewTab { get; }
        void OpenInNewTab(IHbTreeNode node);
        event EventHandler? SelectionChanged;
    }

    public interface IHbTreeContext
    {
        IHbSessionFactory Factory { get; }
        string UserName { get; }
        IReadOnlyList<string> Tablespaces { get; }
        IHbSession GetSession(string tablespace);
        bool IsRoot { get; }
    }

    public interface IHbDockService
    {
        void OpenNode(IHbTreeNode node, IHbTreeContext context);
    }

    public sealed class HbTreeContext : IHbTreeContext, IDisposable
    {
        private string _password;
        private readonly TablespaceSessionRegistry _registry = new();

        public HbTreeContext(IHbSessionFactory factory, string userName, string password, LoginInfo login)
        {
            Factory = factory;
            UserName = userName;
            _password = password;
            Login = login;
        }

        public IHbSessionFactory Factory { get; }

        public string UserName { get; }

        public LoginInfo Login { get; }

        public IReadOnlyList<string> Tablespaces => Login.Tablespaces;

        public IHbSession GetSession(string tablespace) => _registry.Get(Factory, UserName, _password, tablespace);

        public void UpdatePassword(string newPassword)
        {
            _password = newPassword;
        }

        public bool IsRoot => Login.Roles.Contains("root", StringComparer.OrdinalIgnoreCase);

        public void RemoveTablespace(string name)
        {
            _registry.Remove(name);
            Login.Tablespaces = Login.Tablespaces
                .Where(t => !string.Equals(t, name, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public void Dispose() => _registry.Dispose();
    }

    public sealed class TablespaceSessionRegistry : IDisposable
    {
        private readonly Dictionary<string, IHbSession> _sessions = new();

        public IHbSession Get(IHbSessionFactory factory, string userName, string password, string tablespace)
        {
            if (_sessions.TryGetValue(tablespace, out var existing))
            {
                return existing;
            }

            var session = factory.Open(userName, password, tablespace);
            _sessions[tablespace] = session;
            return session;
        }

        public void Remove(string tablespace)
        {
            var key = _sessions.Keys.FirstOrDefault(k => string.Equals(k, tablespace, StringComparison.OrdinalIgnoreCase));
            if (key is not null && _sessions.Remove(key, out var session))
            {
                session.Dispose();
            }
        }

        public void Dispose()
        {
            foreach (var session in _sessions.Values)
            {
                session.Dispose();
            }

            _sessions.Clear();
        }
    }
}

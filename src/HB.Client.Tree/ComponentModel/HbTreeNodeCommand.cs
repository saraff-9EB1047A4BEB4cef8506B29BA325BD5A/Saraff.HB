namespace HB.Client.Tree.ComponentModel
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class SupportedCommandAttribute : Attribute
    {
        public SupportedCommandAttribute(Type commandType, int order = 0)
        {
            CommandType = commandType;
            Order = order;
        }

        public Type CommandType { get; }

        public int Order { get; }
    }

    public abstract class HbTreeNodeCommand
    {
        public abstract string Name { get; }

        public virtual string ImageKey => HbIcons.Command;

        public virtual IEnumerable<HbTreeNodeCommand> Items => Array.Empty<HbTreeNodeCommand>();

        public virtual void Invoke(IHbTree tree, IHbTreeNode node)
        {
        }
    }
}

namespace HB.Client.Tree.ComponentModel
{
    public abstract class HbTreeNode : IHbTreeNode
    {
        public HbTreeContext? Context { get; set; }

        public virtual string ImageKey => HbIcons.Default;

        public virtual string? ValueImageKey => null;

        public abstract string Name { get; }

        public virtual string? Value => null;

        public virtual string? Comment => null;

        public virtual bool HasChilds => false;

        public virtual IEnumerable<IHbTreeNode> GetChildren() => Array.Empty<IHbTreeNode>();

        public virtual IEnumerable<HbTreeNodeCommand> Commands => Array.Empty<HbTreeNodeCommand>();

        public virtual void Invoke()
        {
        }

        protected IHbTreeNode Child(IHbTreeNode node)
        {
            if (node is HbTreeNode hb)
            {
                hb.Context = Context;
            }

            return node;
        }
    }
}

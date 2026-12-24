using HB.Client.Tree.ComponentModel;
using WeifenLuo.WinFormsUI.Docking;

namespace HB.Client.Tree
{
    public sealed class HbDockService : IHbDockService
    {
        private readonly DockPanel _dockPanel;

        public HbDockService(DockPanel dockPanel)
        {
            _dockPanel = dockPanel;
        }

        public void OpenNode(IHbTreeNode node, IHbTreeContext context)
        {
            var control = new HbTreeControl(this);
            var content = new TreeDockContent(node.Name, control, closable: true);
            content.Show(_dockPanel, DockState.Document);
            control.LoadTree(context, node);
        }
    }
}

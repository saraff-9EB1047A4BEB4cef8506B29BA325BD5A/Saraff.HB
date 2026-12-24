using WeifenLuo.WinFormsUI.Docking;

namespace HB.Client.Tree
{
    public sealed class TreeDockContent : DockContent
    {
        private readonly bool _closable;

        public TreeDockContent(string title, HbTreeControl tree, bool closable)
        {
            _closable = closable;
            Text = title;
            TabText = title;
            ToolTipText = title;
            CloseButton = closable;
            AllowEndUserDocking = closable;
            DockAreas = closable
                ? DockAreas.Float | DockAreas.DockLeft | DockAreas.DockRight
                  | DockAreas.DockTop | DockAreas.DockBottom | DockAreas.Document
                : DockAreas.Document;
            ShowHint = DockState.Document;
            tree.Dock = DockStyle.Fill;
            Controls.Add(tree);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_closable)
            {
                e.Cancel = true;
                return;
            }

            base.OnFormClosing(e);
        }
    }
}

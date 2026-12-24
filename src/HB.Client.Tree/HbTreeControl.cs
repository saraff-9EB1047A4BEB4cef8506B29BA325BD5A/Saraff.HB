using System.Runtime.InteropServices;
using HB.Application;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Client.Tree.Theming;

using HB.Localization;

namespace HB.Client.Tree
{
    public sealed class HbTreeControl : UserControl, IHbTree
    {
        private static readonly Color DarkHeaderBack = Color.FromArgb(25, 25, 25);
        private readonly HbListView _list = new();
        private readonly Dictionary<ListViewItem, IHbTreeNode> _itemToNode = new();
        private readonly Dictionary<IHbTreeNode, ListViewItem> _nodeToItem = new();
        private readonly HashSet<IHbTreeNode> _expanded = new();
        private readonly HashSet<IHbDataChangeNotifier> _subscribed = new();
        private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 5000 };
        private HbTreeContext? _context;
        private readonly IHbDockService? _dockService;
        private readonly ToolTip _toolTip = new() { ShowAlways = true, AutoPopDelay = 10000, ReshowDelay = 0, InitialDelay = 0 };
        private ImageList? _imageList;
        private int _imageListDpi;
        private string? _tooltipKey;
        private ListViewItem? _selectedItem;

        public HbTreeControl()
        {
            Build();
        }

        public HbTreeControl(IHbDockService? dockService) : this()
        {
            _dockService = dockService;
        }

        public IHbTreeNode? SelectedNode => _list.SelectedItems.Count > 0 ? _itemToNode.GetValueOrDefault(_list.SelectedItems[0]) : null;

        public bool CanOpenInNewTab => _dockService is not null && _context is not null;

        public event EventHandler? SelectionChanged;

        public void OpenInNewTab(IHbTreeNode node)
        {
            if (_dockService is not null && _context is not null)
            {
                _dockService.OpenNode(node, _context);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pollTimer.Stop();
                _pollTimer.Dispose();
                foreach (var notifier in _subscribed)
                {
                    notifier.Changed -= OnDataChanged;
                }

                _subscribed.Clear();
                DisposeNodes();
                _list.AfterPaint = null;
                _list.SmallImageList = null;
                _imageList?.Dispose();
                _imageList = null;
                _toolTip.Dispose();
            }

            base.Dispose(disposing);
        }

        public void LoadTree(IHbTreeContext context, IHbTreeNode root)
        {
            _context = (HbTreeContext)context;
            if (root is HbTreeNode hb)
            {
                hb.Context = _context;
            }

            DisposeNodes();
            _list.Items.Clear();
            _itemToNode.Clear();
            _nodeToItem.Clear();
            _expanded.Clear();
            _selectedItem = null;

            InsertItem(0, root, 0);
            if (root.HasChilds)
            {
                Expand(root);
            }

            AutoExpandDefault();
        }

        private void AutoExpandDefault()
        {
            var tablespacesNode = _nodeToItem.Keys.OfType<TablespacesNode>().FirstOrDefault();
            if (tablespacesNode is null)
            {
                return;
            }

            Expand(tablespacesNode);
            ExpandSingleChildChains(tablespacesNode);

            var balancesNode = _nodeToItem.Keys.OfType<BalancesNode>().FirstOrDefault();
            if (balancesNode is not null)
            {
                Expand(balancesNode);
            }
        }

        private void DisposeNodes()
        {
            foreach (var node in _nodeToItem.Keys.OfType<IDisposable>()) node.Dispose();
            _nodeToItem.Clear();
        }

        private void ExpandSingleChildChains(IHbTreeNode node)
        {
            var children = _nodeToItem.Keys.Where(n => GetParent(n) == node).ToList();
            if (children.Count != 1)
            {
                return;
            }

            var child = children[0];
            if (!child.HasChilds)
            {
                return;
            }

            Expand(child);
            ExpandSingleChildChains(child);
        }

        public void Refresh(IHbTreeNode node)
        {
            bool wasExpanded = _expanded.Contains(node);
            if (wasExpanded && node is OperationsBranchNode branch)
            {
                RefreshOperations(branch);
                return;
            }

            if (wasExpanded && node is AccountPropertiesRootNode properties)
            {
                RefreshAccountProperties(properties);
                return;
            }

            if (wasExpanded)
            {
                Collapse(node);
            }

            UpdateItemContent(node);
            if (wasExpanded)
            {
                Expand(node);
            }
        }

        private void RefreshAccountProperties(AccountPropertiesRootNode root)
        {
            var expandedKeys = CaptureExpandedPropertyKeys(root);

            var selectionKeys = new List<object>();
            var current = SelectedNode;
            while (current is not null && current != root)
            {
                if (PropertyKey(current) is { } key)
                {
                    selectionKeys.Add(key);
                }

                current = GetParent(current);
            }
            selectionKeys.Reverse();

            Collapse(root);
            Expand(root);

            foreach (var key in expandedKeys)
            {
                var target = FindPropertyNode(root, key);
                if (target is not null && target != root)
                {
                    Expand(target);
                }
            }

            if (selectionKeys.Count > 0)
            {
                IHbTreeNode selection = root;
                foreach (var key in selectionKeys)
                {
                    var child = GetVisibleChildren(selection).FirstOrDefault(n => Equals(PropertyKey(n), key));
                    if (child is null)
                    {
                        break;
                    }

                    selection = child;
                }

                if (selection != root)
                {
                    SelectNode(selection);
                }
            }
        }

        private List<object> CaptureExpandedPropertyKeys(IHbTreeNode node)
        {
            var keys = new List<object>();
            if (!_expanded.Contains(node))
            {
                return keys;
            }

            foreach (var child in GetVisibleChildren(node))
            {
                if (!_expanded.Contains(child))
                {
                    continue;
                }

                if (PropertyKey(child) is { } key)
                {
                    keys.Add(key);
                }

                keys.AddRange(CaptureExpandedPropertyKeys(child));
            }

            return keys;
        }

        private IHbTreeNode? FindPropertyNode(IHbTreeNode node, object key)
        {
            foreach (var child in GetVisibleChildren(node))
            {
                if (Equals(PropertyKey(child), key))
                {
                    return child;
                }

                var found = FindPropertyNode(child, key);
                if (found is not null)
                {
                    return found;
                }
            }

            return null;
        }

        private static object? PropertyKey(IHbTreeNode node)
        {
            return node switch
            {
                AccountPropertyNode accountNode => accountNode.Account.Id,
                AccountReadOnlyGroupPropertyNode groupNode => groupNode.Account.Id,
                LiabilityKindPropertyNode liabilityNode => liabilityNode.GroupCode,
                _ => null
            };
        }

        private void RefreshOperations(OperationsBranchNode branch)
        {
            var selectionPath = new Stack<object>();
            var current = SelectedNode;
            while (current is not null && current != branch)
            {
                selectionPath.Push(OperationKey(current));
                current = GetParent(current);
            }
            bool restoreSelection = current == branch && selectionPath.Count > 0;
            var expanded = new HashSet<object>();
            CaptureExpansion(branch);

            Collapse(branch);
            Expand(branch);
            RestoreExpansion(branch);

            if (restoreSelection)
            {
                IHbTreeNode selection = branch;
                foreach (var key in selectionPath)
                {
                    var child = GetVisibleChildren(selection).FirstOrDefault(n => Equals(OperationKey(n), key));
                    if (child is null)
                    {
                        break;
                    }
                    selection = child;
                }
                SelectNode(selection);
            }

            void CaptureExpansion(IHbTreeNode parent)
            {
                foreach (var child in GetVisibleChildren(parent).Where(_expanded.Contains))
                {
                    expanded.Add(OperationKey(child));
                    CaptureExpansion(child);
                }
            }

            void RestoreExpansion(IHbTreeNode parent)
            {
                foreach (var child in GetVisibleChildren(parent).Where(n => n.HasChilds && expanded.Contains(OperationKey(n))))
                {
                    Expand(child);
                    RestoreExpansion(child);
                }
            }
        }

        private static object OperationKey(IHbTreeNode node) => node switch
        {
            OperationsYearNode year => ("year", year.Year),
            OperationsMonthNode month => (month.Year, month.Month),
            OperationsDateNode day => day.Date,
            OperationNode row => row.Transaction.Id,
            _ => node
        };

        public void Expand(IHbTreeNode node)
        {
            if (!node.HasChilds || _expanded.Contains(node))
            {
                return;
            }

            _expanded.Add(node);
            int index = IndexOf(node);
            if (index < 0)
            {
                return;
            }

            UpdateItemContent(node);

            var children = node.GetChildren().ToList();
            int insertAt = index + 1;
            foreach (var child in children)
            {
                if (child is HbTreeNode hb)
                {
                    hb.Context = _context;
                }

                InsertItem(insertAt, child, _list.Items[index].IndentCount + 1);
                insertAt++;
            }

            if (node is TablespaceChildNode tc)
            {
                try
                {
                    if (tc.Session.GetService(typeof(IHbDataChangeNotifier)) is IHbDataChangeNotifier notifier && _subscribed.Add(notifier))
                    {
                        notifier.Changed += OnDataChanged;
                    }
                }
                catch
                {
                }
            }
        }

        public void Collapse(IHbTreeNode node)
        {
            if (!_expanded.Remove(node))
            {
                return;
            }

            int index = IndexOf(node);
            if (index < 0)
            {
                return;
            }

            int parentIndent = _list.Items[index].IndentCount;
            var toRemove = new List<ListViewItem>();
            for (int j = index + 1; j < _list.Items.Count && _list.Items[j].IndentCount > parentIndent; j++)
            {
                toRemove.Add(_list.Items[j]);
            }

            foreach (var item in toRemove)
            {
                _list.Items.Remove(item);
                if (_itemToNode.TryGetValue(item, out var n))
                {
                    _itemToNode.Remove(item);
                    _nodeToItem.Remove(n);
                    _expanded.Remove(n);
                    (n as IDisposable)?.Dispose();
                }
            }

            UpdateItemContent(node);
        }

        private void OnDataChanged(object? sender, HbDataChangeEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => OnDataChanged(sender, e));
                return;
            }

            var nodes = _nodeToItem.Keys
                .Where(n => e.Kind == HbDataChangeKind.Transactions
                    ? n is BalancesNode || n is OperationsBranchNode
                    : n is OperationsBranchNode || n is AccountPropertiesRootNode)
                .ToList();

            foreach (var node in nodes)
            {
                if (node is BalancesNode balances)
                {
                    RefreshBalancesNode(balances);
                }
                else
                {
                    Refresh(node);
                }
            }
        }

        internal void RefreshBalances()
        {
            var nodes = _nodeToItem.Keys.OfType<BalancesNode>().ToList();
            foreach (var node in nodes)
            {
                RefreshBalancesNode(node);
            }
        }

        private void RefreshBalancesNode(BalancesNode node)
        {
            if (!_expanded.Contains(node))
            {
                return;
            }

            try
            {
                ReconcileLeafChildren(node);
            }
            catch
            {
            }
        }

        private void ReconcileLeafChildren(IHbTreeNode parent)
        {
            if (!_expanded.Contains(parent))
            {
                return;
            }

            int parentIndex = IndexOf(parent);
            if (parentIndex < 0)
            {
                return;
            }

            var fresh = parent.GetChildren().ToList();
            int parentIndent = _list.Items[parentIndex].IndentCount;
            var existing = new List<(IHbTreeNode Node, ListViewItem Item)>();
            for (int i = parentIndex + 1; i < _list.Items.Count && _list.Items[i].IndentCount > parentIndent; i++)
            {
                var item = _list.Items[i];
                if (item.IndentCount == parentIndent + 1 && _itemToNode.TryGetValue(item, out var node))
                {
                    existing.Add((node, item));
                }
            }

            if (existing.Count == fresh.Count)
            {
                bool same = true;
                for (int i = 0; i < fresh.Count; i++)
                {
                    if (!NodeContentEquals(existing[i].Node, fresh[i]))
                    {
                        same = false;
                        break;
                    }
                }

                if (same)
                {
                    foreach (var node in fresh)
                    {
                        (node as IDisposable)?.Dispose();
                    }

                    return;
                }
            }

            var byKey = new Dictionary<string, (IHbTreeNode Node, ListViewItem Item)>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in existing)
            {
                byKey[entry.Node.Name] = entry;
            }

            var usedItems = new HashSet<ListViewItem>();
            _list.BeginUpdate();
            try
            {
                for (int i = 0; i < fresh.Count; i++)
                {
                    var freshNode = fresh[i];
                    int targetIndex = parentIndex + 1 + i;
                    if (byKey.TryGetValue(freshNode.Name, out var match) && usedItems.Add(match.Item))
                    {
                        if (!NodeContentEquals(match.Node, freshNode))
                        {
                            _nodeToItem.Remove(match.Node);
                            (match.Node as IDisposable)?.Dispose();
                            if (freshNode is HbTreeNode hb)
                            {
                                hb.Context = _context;
                            }

                            _itemToNode[match.Item] = freshNode;
                            _nodeToItem[freshNode] = match.Item;
                            UpdateItemContent(freshNode);
                        }
                        else
                        {
                            (freshNode as IDisposable)?.Dispose();
                        }

                        int currentIndex = _list.Items.IndexOf(match.Item);
                        if (currentIndex != targetIndex)
                        {
                            _list.Items.Remove(match.Item);
                            _list.Items.Insert(targetIndex, match.Item);
                        }
                    }
                    else
                    {
                        if (freshNode is HbTreeNode hb)
                        {
                            hb.Context = _context;
                        }

                        InsertItem(targetIndex, freshNode, parentIndent + 1);
                    }
                }

                foreach (var entry in existing)
                {
                    if (usedItems.Contains(entry.Item))
                    {
                        continue;
                    }

                    _list.Items.Remove(entry.Item);
                    _itemToNode.Remove(entry.Item);
                    _nodeToItem.Remove(entry.Node);
                    (entry.Node as IDisposable)?.Dispose();
                }
            }
            finally
            {
                _list.EndUpdate();
            }
        }

        private static bool NodeContentEquals(IHbTreeNode left, IHbTreeNode right)
        {
            return string.Equals(left.Name, right.Name, StringComparison.Ordinal)
                && string.Equals(left.Value, right.Value, StringComparison.Ordinal)
                && string.Equals(left.Comment, right.Comment, StringComparison.Ordinal)
                && string.Equals(left.ImageKey, right.ImageKey, StringComparison.Ordinal)
                && left.HasChilds == right.HasChilds;
        }

        public IHbTreeNode? GetParent(IHbTreeNode node)
        {
            int index = IndexOf(node);
            if (index <= 0)
            {
                return null;
            }

            int indent = _list.Items[index].IndentCount;
            for (int j = index - 1; j >= 0; j--)
            {
                if (_list.Items[j].IndentCount < indent)
                {
                    return _itemToNode.GetValueOrDefault(_list.Items[j]);
                }
            }

            return null;
        }

        public IReadOnlyList<IHbTreeNode> GetVisibleChildren(IHbTreeNode node)
        {
            int index = IndexOf(node);
            if (index < 0 || !_expanded.Contains(node))
            {
                return Array.Empty<IHbTreeNode>();
            }

            var children = new List<IHbTreeNode>();
            int indent = _list.Items[index].IndentCount;
            for (int i = index + 1; i < _list.Items.Count && _list.Items[i].IndentCount > indent; i++)
            {
                var item = _list.Items[i];
                if (item.IndentCount == indent + 1)
                {
                    children.Add(_itemToNode[item]);
                }
            }

            return children;
        }

        public void SelectNode(IHbTreeNode node)
        {
            if (_nodeToItem.TryGetValue(node, out var item))
            {
                item.Selected = true;
                item.Focused = true;
                item.EnsureVisible();
            }
        }

        public string GetPath(IHbTreeNode node)
        {
            var parts = new Stack<string>();
            IHbTreeNode? current = node;
            while (current is not null)
            {
                parts.Push(current.Name);
                current = GetParent(current);
            }

            return string.Join(" / ", parts);
        }

        private void Build()
        {
            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.MultiSelect = false;
            var palette = HbThemeManager.Palette;
            _list.BackColor = palette.Surface;
            _list.ForeColor = palette.TextPrimary;
            _imageListDpi = CurrentDpi;
            _imageList = HbImageProvider.Build(palette, _imageListDpi);
            _list.SmallImageList = _imageList;
            DpiChangedAfterParent += (_, _) => RebuildImageList();
            _list.ShowItemToolTips = false;
            _toolTip.BackColor = palette.ToolTipBack;
            _toolTip.ForeColor = palette.ToolTipText;

            _list.Columns.Add(HbText.Get(HbKeys.Tree.Column.Name), 260);
            _list.Columns.Add(HbText.Get(HbKeys.Tree.Column.Value), 150, HorizontalAlignment.Right);
            _list.Columns.Add(HbText.Get(HbKeys.Tree.Column.Note), 180);

            if (palette.IsDark)
            {
                _list.DarkOwnerDraw = true;
                _list.OwnerDraw = true;
                _list.DrawColumnHeader += OnDrawColumnHeader;
                _list.DrawItem += OnDrawItem;
                _list.DrawSubItem += OnDrawSubItem;
                _list.AfterPaint = PaintDarkListBackground;
            }

            _list.DoubleClick += OnDoubleClick;
            _list.MouseUp += OnMouseUp;
            _list.MouseClick += OnMouseClick;
            _list.MouseMove += OnMouseMove;
            _list.MouseLeave += (_, _) => HideToolTip();
            _list.SelectedIndexChanged += OnSelectedIndexChanged;

            Controls.Add(_list);

            _pollTimer.Tick += (_, _) =>
            {
                if (Visible && IsHandleCreated)
                {
                    RefreshBalances();
                }
            };
            _pollTimer.Start();
        }

        private int CurrentDpi => DeviceDpi > 0 ? DeviceDpi : 96;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_imageList is not null && _imageListDpi != CurrentDpi)
            {
                RebuildImageList();
            }
        }

        private void RebuildImageList()
        {
            var dpi = CurrentDpi;
            if (_imageList is null || dpi == _imageListDpi)
            {
                return;
            }

            var next = HbImageProvider.Build(HbThemeManager.Palette, dpi);
            var previous = _imageList;
            _imageList = next;
            _imageListDpi = dpi;
            _list.SmallImageList = next;
            previous.Dispose();
            _list.Invalidate();
        }

        private void InsertItem(int index, IHbTreeNode node, int indent)
        {
            var item = new ListViewItem(PrefixOf(node, _expanded.Contains(node)) + node.Name, node.ImageKey)
            {
                Tag = node,
                IndentCount = indent
            };
            item.SubItems.Add(node.Value ?? string.Empty);
            item.SubItems.Add(node.Comment ?? string.Empty);

            _list.Items.Insert(index, item);
            _itemToNode[item] = node;
            _nodeToItem[node] = item;
        }

        private void UpdateItemContent(IHbTreeNode node)
        {
            if (_nodeToItem.TryGetValue(node, out var item))
            {
                item.Text = PrefixOf(node, _expanded.Contains(node)) + node.Name;
                item.SubItems[1].Text = node.Value ?? string.Empty;
                item.SubItems[2].Text = node.Comment ?? string.Empty;
            }
        }

        private int IndexOf(IHbTreeNode node) => _nodeToItem.TryGetValue(node, out var item) ? _list.Items.IndexOf(item) : -1;

        internal ListViewItem? GetItemForNode(IHbTreeNode node) => _nodeToItem.GetValueOrDefault(node);

        private static string PrefixOf(IHbTreeNode node, bool expanded) => node.HasChilds ? (expanded ? "▾ " : "▸ ") : "   ";

        private void OnSelectedIndexChanged(object? sender, EventArgs e)
        {
            InvalidateRow(_selectedItem);
            _selectedItem = _list.SelectedItems.Count > 0 ? _list.SelectedItems[0] : null;
            InvalidateRow(_selectedItem);
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void InvalidateRow(ListViewItem? item)
        {
            if (item is null || item.ListView != _list || !_list.Items.Contains(item))
            {
                return;
            }

            var bounds = item.GetBounds(ItemBoundsPortion.Entire);
            bounds.X = 0;
            bounds.Width = _list.ClientSize.Width;
            _list.Invalidate(bounds);
        }

        private void OnDoubleClick(object? sender, EventArgs e)
        {
            var node = SelectedNode;
            if (node is null || node.HasChilds)
            {
                return;
            }

            node.Invoke();
        }

        private void OnMouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            var item = _list.GetItemAt(e.X, e.Y);
            if (item is null || !_itemToNode.TryGetValue(item, out var node))
            {
                return;
            }

            item.Selected = true;
            if (node.HasChilds)
            {
                if (_expanded.Contains(node))
                {
                    Collapse(node);
                }
                else
                {
                    Expand(node);
                }
            }
        }

        private void OnMouseMove(object? sender, MouseEventArgs e)
        {
            var hit = _list.HitTest(e.X, e.Y);
            if (hit.Item is null || !_itemToNode.TryGetValue(hit.Item, out var node))
            {
                HideToolTip();
                return;
            }

            int column = hit.SubItem is null ? 0 : hit.Item.SubItems.IndexOf(hit.SubItem);
            if (column < 0)
            {
                column = 0;
            }

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(node.Name))
            {
                parts.Add(node.Name);
            }

            if (!string.IsNullOrWhiteSpace(node.Value))
            {
                parts.Add(node.Value);
            }

            if (!string.IsNullOrWhiteSpace(node.Comment))
            {
                parts.Add(node.Comment);
            }

            string text = string.Join(Environment.NewLine, parts);
            if (string.IsNullOrWhiteSpace(text))
            {
                HideToolTip();
                return;
            }

            string tipKey = hit.Item.Index + ":" + column + ":" + text;
            if (_tooltipKey != tipKey)
            {
                _toolTip.Show(text, _list, e.X + 16, e.Y + 16);
                _tooltipKey = tipKey;
            }
        }

        private void HideToolTip()
        {
            _toolTip.Hide(_list);
            _tooltipKey = null;
        }

        private void OnMouseUp(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
            {
                return;
            }

            var item = _list.GetItemAt(e.X, e.Y);
            if (item is null || !_itemToNode.TryGetValue(item, out var node))
            {
                return;
            }

            _list.SelectedItems.Clear();
            item.Selected = true;

            var menu = BuildContextMenu(node);
            if (menu.Items.Count > 0)
            {
                menu.Show(_list, e.Location);
            }
        }

        internal ContextMenuStrip BuildContextMenu(IHbTreeNode node)
        {
            var iconSize = SystemInformation.SmallIconSize.Width;
            var menu = new ContextMenuStrip
            {
                ImageScalingSize = new Size(iconSize, iconSize)
            };
            AddCommandItems(menu.Items, node.Commands, node, this, iconSize);

            if (menu.Items.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
            }

            menu.Items.Add(CreateMenuItem(HbText.Get(HbKeys.Tree.Context.CopyFullPath), HbIcons.CopyPath, iconSize, (_, _) => Clipboard.SetText(GetPath(node))));

            if (CanOpenInNewTab)
            {
                menu.Items.Add(CreateMenuItem(HbText.Get(HbKeys.Tree.Context.OpenInNewWindow), HbIcons.OpenInNewWindow, iconSize, (_, _) => OpenInNewTab(node)));
            }

            return menu;
        }

        private static ToolStripMenuItem CreateMenuItem(string text, string imageKey, int iconSize, EventHandler? onClick = null)
        {
            var item = new ToolStripMenuItem(text)
            {
                Image = HbImageProvider.GetMenuIcon(imageKey, iconSize)
            };
            if (onClick is not null)
            {
                item.Click += onClick;
            }

            return item;
        }

        private static void AddCommandItems(ToolStripItemCollection target, IEnumerable<HbTreeNodeCommand> commands, IHbTreeNode node, IHbTree tree, int iconSize)
        {
            foreach (var command in commands)
            {
                var children = command.Items.ToList();
                if (children.Count > 0)
                {
                    var sub = CreateMenuItem(command.Name, command.ImageKey, iconSize);
                    sub.DropDown.ImageScalingSize = new Size(iconSize, iconSize);
                    AddCommandItems(sub.DropDownItems, children, node, tree, iconSize);
                    target.Add(sub);
                }
                else
                {
                    var captured = command;
                    target.Add(CreateMenuItem(command.Name, command.ImageKey, iconSize, (_, _) => captured.Invoke(tree, node)));
                }
            }
        }

        private void OnDrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            var palette = HbThemeManager.Palette;
            using (var brush = new SolidBrush(DarkHeaderBack))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            flags |= e.Header?.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
            var textBounds = Rectangle.Inflate(e.Bounds, -8, 0);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? string.Empty, e.Font ?? _list.Font, textBounds, palette.TextPrimary, flags);
        }

        private void OnDrawItem(object? sender, DrawListViewItemEventArgs e)
        {
            var palette = HbThemeManager.Palette;
            bool selected = e.Item?.Selected == true;
            using (var brush = new SolidBrush(selected ? palette.SelectionBack : palette.Surface))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            if (selected)
            {
                using var pen = new Pen(palette.Accent);
                e.Graphics.DrawRectangle(pen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
            }
        }

        private void OnDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            var item = e.Item;
            if (item is null)
            {
                return;
            }

            var palette = HbThemeManager.Palette;
            var foreColor = item.Selected ? palette.SelectionText : palette.TextPrimary;
            var font = item.Font ?? _list.Font;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            var text = e.SubItem?.Text ?? string.Empty;

            if (e.ColumnIndex == 0)
            {
                int iconSize = _list.SmallImageList?.ImageSize.Width ?? HbImageProvider.BaseIconSize;
                int x = e.Bounds.Left + 6 + item.IndentCount * iconSize;
                int imageIndex = ResolveImageIndex(item);
                if (_list.SmallImageList is { } imageList && imageIndex >= 0 && imageIndex < imageList.Images.Count)
                {
                    int y = e.Bounds.Top + (e.Bounds.Height - imageList.ImageSize.Height) / 2;
                    imageList.Draw(e.Graphics, x, y, imageIndex);
                }

                x += iconSize + 4;
                var textBounds = new Rectangle(x, e.Bounds.Top, Math.Max(0, e.Bounds.Right - x - 4), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, text, font, textBounds, foreColor, flags | TextFormatFlags.Left);
                return;
            }

            var align = e.ColumnIndex < _list.Columns.Count ? _list.Columns[e.ColumnIndex].TextAlign : HorizontalAlignment.Left;
            flags |= align switch
            {
                HorizontalAlignment.Right => TextFormatFlags.Right,
                HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
                _ => TextFormatFlags.Left
            };
            var subBounds = Rectangle.Inflate(e.Bounds, -6, 0);
            TextRenderer.DrawText(e.Graphics, text, font, subBounds, foreColor, flags);
        }

        private int ResolveImageIndex(ListViewItem item)
        {
            if (item.ImageIndex >= 0)
            {
                return item.ImageIndex;
            }

            if (_list.SmallImageList is null || string.IsNullOrEmpty(item.ImageKey))
            {
                return -1;
            }

            return _list.SmallImageList.Images.IndexOfKey(item.ImageKey);
        }

        private void PaintDarkListBackground(Graphics graphics)
        {
            var palette = HbThemeManager.Palette;
            int headerHeight = _list.HeaderHeight;
            int bottom = headerHeight;
            if (_list.Items.Count > 0)
            {
                bottom = _list.Items[_list.Items.Count - 1].GetBounds(ItemBoundsPortion.Entire).Bottom;
            }

            bottom = Math.Clamp(bottom, headerHeight, _list.ClientSize.Height);
            if (bottom >= _list.ClientSize.Height)
            {
                return;
            }

            using var brush = new SolidBrush(palette.Surface);
            graphics.FillRectangle(brush, 0, bottom, _list.ClientSize.Width, _list.ClientSize.Height - bottom);
        }

        private static class NativeMethods
        {
            public const int WmPaint = 0x000F;
            public const int LvmGetHeader = 0x101F;
            public const int WmPrintClient = 0x0318;

            [DllImport("user32.dll")]
            public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

            [DllImport("user32.dll")]
            public static extern bool GetClientRect(IntPtr hWnd, out Rect rect);

            [StructLayout(LayoutKind.Sequential)]
            public struct Rect
            {
                public int Left;
                public int Top;
                public int Right;
                public int Bottom;
            }
        }

        private sealed class HeaderOverlay : NativeWindow
        {
            private readonly ListView _list;

            public HeaderOverlay(ListView list)
            {
                _list = list;
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == NativeMethods.WmPaint)
                {
                    using var graphics = Graphics.FromHwnd(Handle);
                    PaintRemainder(graphics);
                }
                else if (m.Msg == NativeMethods.WmPrintClient && m.WParam != IntPtr.Zero)
                {
                    using var graphics = Graphics.FromHdc(m.WParam);
                    PaintRemainder(graphics);
                }
            }

            private void PaintRemainder(Graphics graphics)
            {
                int columnsWidth = 0;
                foreach (ColumnHeader column in _list.Columns)
                {
                    columnsWidth += column.Width;
                }

                if (!NativeMethods.GetClientRect(Handle, out var rect))
                {
                    return;
                }

                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;
                if (columnsWidth >= width)
                {
                    return;
                }

                using var brush = new SolidBrush(DarkHeaderBack);
                graphics.FillRectangle(brush, columnsWidth, 0, width - columnsWidth, height);
            }
        }

        private sealed class HbListView : ListView
        {
            private HeaderOverlay? _headerOverlay;

            public bool DarkOwnerDraw;

            public Action<Graphics>? AfterPaint;

            public int HeaderHeight { get; private set; } = 24;

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                if (!DarkOwnerDraw)
                {
                    return;
                }

                IntPtr header = NativeMethods.SendMessage(Handle, NativeMethods.LvmGetHeader, IntPtr.Zero, IntPtr.Zero);
                if (header == IntPtr.Zero)
                {
                    return;
                }

                if (NativeMethods.GetClientRect(header, out var rect))
                {
                    HeaderHeight = rect.Bottom - rect.Top;
                }

                _headerOverlay = new HeaderOverlay(this);
                _headerOverlay.AssignHandle(header);
            }

            protected override void OnHandleDestroyed(EventArgs e)
            {
                _headerOverlay?.ReleaseHandle();
                _headerOverlay = null;
                base.OnHandleDestroyed(e);
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (!DarkOwnerDraw || AfterPaint is null)
                {
                    return;
                }

                if (m.Msg == NativeMethods.WmPaint)
                {
                    using var graphics = Graphics.FromHwnd(Handle);
                    AfterPaint(graphics);
                }
                else if (m.Msg == NativeMethods.WmPrintClient && m.WParam != IntPtr.Zero)
                {
                    using var graphics = Graphics.FromHdc(m.WParam);
                    AfterPaint(graphics);
                }
            }
        }
    }
}

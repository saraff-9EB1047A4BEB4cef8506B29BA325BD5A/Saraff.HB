using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Theming;
using HB.Contracts;
using HB.Domain;
using HB.Localization;

namespace HB.Client
{
    public sealed class MainForm : Form
    {
        private readonly IHbSession _session;
        private readonly UiSettingsService? _settings;
        private readonly DataGridView _accountsGrid = new();
        private readonly DataGridView _transactionsGrid = new();
        private readonly TreeView _reportTree = new();
        private readonly ToolStripLabel _periodLabel = new();
        private readonly MenuStrip _menu = new() { Dock = DockStyle.Top };
        private readonly ToolStripMenuItem _systemLanguageItem;
        private readonly ToolStripMenuItem _russianLanguageItem;
        private readonly ToolStripMenuItem _englishLanguageItem;
        private HbPeriod _period = new();
        private IHbReporter? _reporter;
        private HbLanguage _language;

        public MainForm(IHbSession session, UiSettingsService? settings = null, HbLanguage? language = null)
        {
            _session = session;
            _settings = settings;
            _language = language ?? HbLanguage.System;

            _systemLanguageItem = new ToolStripMenuItem(HbText.Get(HbKeys.Language.System));
            _russianLanguageItem = new ToolStripMenuItem(HbText.Get(HbKeys.Language.Russian));
            _englishLanguageItem = new ToolStripMenuItem(HbText.Get(HbKeys.Language.English));
            _systemLanguageItem.Click += (_, _) => SelectLanguage(HbLanguage.System);
            _russianLanguageItem.Click += (_, _) => SelectLanguage(HbLanguage.Russian);
            _englishLanguageItem.Click += (_, _) => SelectLanguage(HbLanguage.English);

            var languageMenu = new ToolStripMenuItem(HbText.Get(HbKeys.Tree.Menu.Language));
            languageMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                _systemLanguageItem,
                _russianLanguageItem,
                _englishLanguageItem
            });
            languageMenu.DropDownOpening += (_, _) => UpdateLanguageChecks();

            var viewMenu = new ToolStripMenuItem(HbText.Get(HbKeys.Tree.Menu.View));
            viewMenu.DropDownItems.Add(languageMenu);
            _menu.Items.Add(viewMenu);
            MainMenuStrip = _menu;

            BuildLayout();
            UpdateLanguageChecks();
        }

        private void SelectLanguage(HbLanguage language)
        {
            if (_language == language)
            {
                return;
            }

            _language = language;
            UpdateLanguageChecks();
            if (_settings is not null)
            {
                var current = _settings.Load();
                _settings.Save(new UiSettings { Theme = current.Theme, Language = language });
                _menu.Invalidate(true);
                _menu.Refresh();
                MessageBox.Show(this, HbText.Get(HbKeys.Language.RestartRequired), HbText.Get(HbKeys.Language.Title),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void UpdateLanguageChecks()
        {
            _systemLanguageItem.Checked = _language == HbLanguage.System;
            _russianLanguageItem.Checked = _language == HbLanguage.Russian;
            _englishLanguageItem.Checked = _language == HbLanguage.English;
        }

        private void BuildLayout()
        {
            Text = HbProductInfo.MainTitle;
            Icon = HbAppIcon.Load();
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(920, 620);

            var tabs = new TabControl { Dock = DockStyle.Fill };

            var dataTab = new TabPage(HbText.Get(HbKeys.Client.Main.DataTab));
            var dataLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            dataLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            dataLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));

            ConfigureGrid(_accountsGrid);
            ConfigureGrid(_transactionsGrid);

            var accountsGroup = new GroupBox { Dock = DockStyle.Fill, Text = HbText.Get(HbKeys.Client.Main.AccountsGroup) };
            accountsGroup.Controls.Add(_accountsGrid);
            var transactionsGroup = new GroupBox { Dock = DockStyle.Fill, Text = HbText.Get(HbKeys.Client.Main.TransactionsGroup) };
            transactionsGroup.Controls.Add(_transactionsGrid);

            dataLayout.Controls.Add(accountsGroup, 0, 0);
            dataLayout.Controls.Add(transactionsGroup, 0, 1);
            dataTab.Controls.Add(dataLayout);

            var reportTab = new TabPage(HbText.Get(HbKeys.Client.Main.ReportsTab));
            var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
            toolbar.Items.Add(HbText.Get(HbKeys.Client.Main.Period), null, (_, _) =>
            {
                using var dialog = new HbPeriodDialog(_period);
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    LoadReport(dialog.SelectedPeriod);
            });
            toolbar.Items.Add(HbText.Get(HbKeys.Common.Refresh), null, (_, _) => LoadReport(_period));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(_periodLabel);
            _reportTree.Dock = DockStyle.Fill;
            _reportTree.BeforeExpand += OnReportBeforeExpand;
            reportTab.Controls.Add(_reportTree);
            reportTab.Controls.Add(toolbar);
            tabs.SelectedIndexChanged += (_, _) =>
            {
                if (tabs.SelectedTab == reportTab && _reportTree.Nodes.Count == 0)
                    LoadReport(_period);
            };

            tabs.TabPages.Add(dataTab);
            tabs.TabPages.Add(reportTab);
            Controls.Add(_menu);
            Controls.Add(tabs);
            Controls.SetChildIndex(tabs, 0);
            Controls.SetChildIndex(_menu, 1);

            Shown += async (_, _) => await LoadDataAsync();
        }

        private static void ConfigureGrid(DataGridView grid)
        {
            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        }

        private async Task LoadDataAsync()
        {
            try
            {
                var accounts = _session.GetService<IAccountsService>();
                var transactions = _session.GetService<ITransactionsService>();

                var accountsList = await accounts.GetAccountsAsync();
                _accountsGrid.DataSource = accountsList
                    .Select(a => new { a.Id, a.Code, a.Name, Kind = a.Kind.ToString() })
                    .ToList();

                var transactionsList = await transactions.GetTransactionsAsync();
                _transactionsGrid.DataSource = transactionsList
                    .Select(t => new { t.Id, t.Date, t.DebitAccountId, t.CreditAccountId, t.Amount, t.Quantity })
                    .ToList();

            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, HbText.Get(HbKeys.Common.Error), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LoadReport(HbPeriod period)
        {
            try
            {
                var dates = period.Resolve();
                var reporter = _session.GetService<IHbReportProvider>().GetReporter(dates.From, dates.To);
                TreeNode[] nodes;
                try { nodes = ReadReportNodes(reporter, null); }
                catch { reporter.Dispose(); throw; }
                _reporter?.Dispose();
                _reporter = reporter;
                _reportTree.Nodes.Clear();
                _reportTree.Nodes.AddRange(nodes.Length == 0 ? new[] { new TreeNode(HbText.Get(HbKeys.Reports.EmptyPeriod)) } : nodes);
                _period = period;
                _periodLabel.Text = $"{dates.From:d} – {dates.To:d}";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, HbText.Get(HbKeys.Client.Main.ReportBuildFailed), MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private void OnReportBeforeExpand(object? sender, TreeViewCancelEventArgs e)
        {
            if (_reporter is null || e.Node?.Tag is not string path || e.Node.Nodes.Count != 1 || e.Node.Nodes[0].Tag != null)
            {
                return;
            }

            try
            {
                var children = ReadReportNodes(_reporter, path);
                e.Node.Nodes.Clear();
                e.Node.Nodes.AddRange(children);
            }
            catch (Exception ex)
            {
                e.Cancel = true;
                MessageBox.Show(this, ex.Message, HbText.Get(HbKeys.Client.Main.ReportOpenNodeFailed), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _reporter?.Dispose();
            base.Dispose(disposing);
        }

        private static TreeNode[] ReadReportNodes(IHbReporter reporter, string? path)
        {
            return reporter.GetReportNodes(path).Select(child =>
            {
                var text = child.Sum.HasValue ? $"{child.Name}: {child.Sum:N2}" : child.Name;
                var treeNode = new TreeNode(text) { Tag = child.Path };
                if (child.HasChildren)
                {
                    treeNode.Nodes.Add(new TreeNode("..."));
                }

                return treeNode;
            }).ToArray();
        }
    }
}

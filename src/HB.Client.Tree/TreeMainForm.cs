using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Client.Tree.Theming;
using HB.Contracts;
using HB.Localization;
using WeifenLuo.WinFormsUI.Docking;

namespace HB.Client.Tree
{
    public sealed class TreeMainForm : Form
    {
        private readonly HbTreeContext _context;
        private readonly UiSettingsService? _settings;
        private readonly MenuStrip _menu;
        private readonly ToolStripMenuItem _systemThemeItem;
        private readonly ToolStripMenuItem _lightThemeItem;
        private readonly ToolStripMenuItem _darkThemeItem;
        private readonly ToolStripMenuItem _systemLanguageItem;
        private readonly ToolStripMenuItem _russianLanguageItem;
        private readonly ToolStripMenuItem _englishLanguageItem;
        private DockPanel? _dockPanel;
        private ThemeBase? _theme;
        private HbThemePreference _preference;
        private HbLanguage _language;

        internal Action<string, string>? RestartNoticeHandler;

        public TreeMainForm(HbTreeContext context, HbThemePreference? preference = null, UiSettingsService? settings = null, HbLanguage? language = null)
        {
            _context = context;
            _settings = settings;
            _preference = preference ?? HbThemeManager.Preference;
            _language = language ?? HbLanguage.System;

            Text = HbProductInfo.TreeTitle;
            Icon = HbAppIcon.Load();
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(980, 640);

            _systemThemeItem = new ToolStripMenuItem(HbText.Get(HbKeys.Theme.System));
            _lightThemeItem = new ToolStripMenuItem(HbText.Get(HbKeys.Theme.Light));
            _darkThemeItem = new ToolStripMenuItem(HbText.Get(HbKeys.Theme.Dark));
            _systemThemeItem.Click += (_, _) => SelectTheme(HbThemePreference.System);
            _lightThemeItem.Click += (_, _) => SelectTheme(HbThemePreference.Light);
            _darkThemeItem.Click += (_, _) => SelectTheme(HbThemePreference.Dark);

            var themeMenu = new ToolStripMenuItem(HbText.Get(HbKeys.Tree.Menu.Theme));
            themeMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                _systemThemeItem,
                _lightThemeItem,
                _darkThemeItem
            });
            themeMenu.DropDownOpening += (_, _) => UpdateThemeChecks();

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
            viewMenu.DropDownItems.Add(themeMenu);
            viewMenu.DropDownItems.Add(languageMenu);

            var changePasswordItem = new ToolStripMenuItem(HbText.Get(HbKeys.Tree.Menu.ChangePassword));
            changePasswordItem.Click += (_, _) => ChangePassword();
            var fileMenu = new ToolStripMenuItem(HbText.Get(HbKeys.Tree.Menu.File));
            fileMenu.DropDownItems.Add(changePasswordItem);

            _menu = new MenuStrip { Dock = DockStyle.Top };
            _menu.Items.Add(fileMenu);
            _menu.Items.Add(viewMenu);
            MainMenuStrip = _menu;

            HbThemeManager.Apply(_preference);
            BuildDockWorkspace();
            Controls.Add(_menu);
            ArrangeControls();
            UpdateThemeChecks();
            UpdateLanguageChecks();
        }

        private void ChangePassword()
        {
            using var dialog = new ChangePasswordDialog();
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            var caption = HbText.Get(HbKeys.Tree.ChangePassword.Title);
            try
            {
                var service = _context.Factory.GetSystemService(typeof(IAuthenticationService)) as IAuthenticationService
                    ?? throw new HbException(HbText.Get(HbKeys.Errors.Auth.ChangeServiceUnavailable));
                service.ChangePasswordAsync(_context.UserName, dialog.CurrentPassword, dialog.NewPassword).GetAwaiter().GetResult();
                _context.UpdatePassword(dialog.NewPassword);
                MessageBox.Show(this, HbText.Get(HbKeys.Tree.ChangePassword.Success), caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (HbException ex)
            {
                MessageBox.Show(this, ex.Message, caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SelectTheme(HbThemePreference preference)
        {
            if (_preference == preference)
            {
                return;
            }

            _preference = preference;
            HbThemeManager.Apply(preference);
            _settings?.Update(settings =>
            {
                settings.Theme = preference;
                settings.Language = _language;
            });
            RebuildDockWorkspace();
            UpdateThemeChecks();
            _menu.Invalidate(true);
            _menu.Refresh();
            Invalidate(true);
        }

        private void SelectLanguage(HbLanguage language)
        {
            if (_language == language)
            {
                return;
            }

            _language = language;
            if (_settings is not null)
            {
                _settings.Update(settings =>
                {
                    settings.Theme = _preference;
                    settings.Language = language;
                });
                UpdateLanguageChecks();
                _menu.Invalidate(true);
                _menu.Refresh();
                var text = HbText.Get(HbKeys.Language.RestartRequired);
                var caption = HbText.Get(HbKeys.Language.Title);
                if (RestartNoticeHandler is { } handler)
                {
                    handler(text, caption);
                }
                else
                {
                    MessageBox.Show(this, text, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            else
            {
                UpdateLanguageChecks();
            }
        }

        private void UpdateThemeChecks()
        {
            _systemThemeItem.Checked = _preference == HbThemePreference.System;
            _lightThemeItem.Checked = _preference == HbThemePreference.Light;
            _darkThemeItem.Checked = _preference == HbThemePreference.Dark;
        }

        private void UpdateLanguageChecks()
        {
            _systemLanguageItem.Checked = _language == HbLanguage.System;
            _russianLanguageItem.Checked = _language == HbLanguage.Russian;
            _englishLanguageItem.Checked = _language == HbLanguage.English;
        }

        private void RebuildDockWorkspace()
        {
            DisposeDockWorkspace();
            BuildDockWorkspace();
            ArrangeControls();
        }

        private void BuildDockWorkspace()
        {
            _theme = HbThemeManager.CreateDockTheme();
            _dockPanel = new DockPanel
            {
                Dock = DockStyle.Fill,
                Theme = _theme,
                DocumentStyle = DocumentStyle.DockingWindow,
                DefaultFloatWindowSize = new Size(800, 600)
            };
            Controls.Add(_dockPanel);

            var dockService = new HbDockService(_dockPanel);
            var rootControl = new HbTreeControl(dockService);
            var rootContent = new TreeDockContent(HbText.Get(HbKeys.Tree.RootTitle), rootControl, closable: false);
            rootContent.Show(_dockPanel, DockState.Document);
            rootControl.LoadTree(_context, new RootNode());
        }

        private void ArrangeControls()
        {
            if (_dockPanel is not null && Controls.Contains(_dockPanel) && Controls.Contains(_menu))
            {
                Controls.SetChildIndex(_dockPanel, 0);
                Controls.SetChildIndex(_menu, 1);
            }
        }

        private void DisposeDockWorkspace()
        {
            if (_dockPanel is null)
            {
                return;
            }

            foreach (var content in _dockPanel.Contents.ToArray())
            {
                if (content is DockContent dockContent && !dockContent.IsDisposed)
                {
                    dockContent.Dispose();
                }
            }

            Controls.Remove(_dockPanel);
            _dockPanel.Dispose();
            _theme?.Dispose();
            _dockPanel = null;
            _theme = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeDockWorkspace();
            }

            base.Dispose(disposing);
        }
    }
}

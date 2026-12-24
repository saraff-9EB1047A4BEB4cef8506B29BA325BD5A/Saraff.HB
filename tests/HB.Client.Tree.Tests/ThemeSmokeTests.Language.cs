using System.Globalization;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Theming;
using HB.Localization;
using WeifenLuo.WinFormsUI.Docking;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed partial class ThemeSmokeTests
    {
        [Fact]
        public void TreeMainForm_SelectsLanguageAndPersistsForRestart()
        {
            RunSta(() =>
            {
                var savedUi = CultureInfo.CurrentUICulture;
                var dir = Path.Combine(Path.GetTempPath(), "hb-tree-language-" + Guid.NewGuid().ToString("N"));
                var settingsPath = Path.Combine(dir, "ui-settings.json");
                try
                {
                    CultureInfo.CurrentUICulture = HbLocalization.RussianCulture;
                    HbThemeManager.Apply(HbThemePreference.Light);
                    var settings = new UiSettingsService(settingsPath);
                    using var factory = new StubSessionFactory();
                    using var context = new HbTreeContext(factory, "admin", string.Empty, factory.Login("admin", string.Empty));
                    using var form = new TreeMainForm(context, HbThemePreference.Light, settings, HbLanguage.Russian)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-3000, -3000),
                        ShowInTaskbar = false
                    };
                    var notices = new List<(string Text, string Caption)>();
                    form.RestartNoticeHandler = (text, caption) => notices.Add((text, caption));

                    form.Show();
                    System.Windows.Forms.Application.DoEvents();

                    var menu = Assert.Single(form.Controls.OfType<MenuStrip>());
                    var viewMenu = Assert.IsType<ToolStripMenuItem>(menu.Items[1]);
                    Assert.Equal("Вид", viewMenu.Text);
                    var themeMenu = Assert.IsType<ToolStripMenuItem>(viewMenu.DropDownItems[0]);
                    Assert.Equal("Тема", themeMenu.Text);
                    var languageMenu = Assert.IsType<ToolStripMenuItem>(viewMenu.DropDownItems[1]);
                    Assert.Equal("Язык", languageMenu.Text);

                    var systemItem = Assert.IsType<ToolStripMenuItem>(languageMenu.DropDownItems[0]);
                    var russianItem = Assert.IsType<ToolStripMenuItem>(languageMenu.DropDownItems[1]);
                    var englishItem = Assert.IsType<ToolStripMenuItem>(languageMenu.DropDownItems[2]);
                    Assert.Equal("Как в системе", systemItem.Text);
                    Assert.Equal("Русский", russianItem.Text);
                    Assert.Equal("English", englishItem.Text);
                    Assert.True(russianItem.Checked);
                    Assert.False(systemItem.Checked);
                    Assert.False(englishItem.Checked);

                    var titleBefore = form.Text;
                    var dockBefore = Assert.Single(form.Controls.OfType<DockPanel>());

                    englishItem.PerformClick();
                    System.Windows.Forms.Application.DoEvents();

                    Assert.True(englishItem.Checked);
                    Assert.False(russianItem.Checked);
                    Assert.Equal(HbLanguage.English, settings.Load().Language);
                    Assert.Equal(HbThemePreference.Light, settings.Load().Theme);
                    Assert.Equal(titleBefore, form.Text);
                    Assert.Equal("Файл", Assert.IsType<ToolStripMenuItem>(menu.Items[0]).Text);
                    Assert.Same(dockBefore, Assert.Single(form.Controls.OfType<DockPanel>()));
                    var notice = Assert.Single(notices);
                    Assert.Equal("Язык интерфейса изменится после перезапуска приложения.", notice.Text);
                    Assert.Equal("Язык", notice.Caption);

                    englishItem.PerformClick();
                    System.Windows.Forms.Application.DoEvents();
                    Assert.Single(notices);

                    form.Close();
                    CultureInfo.CurrentUICulture = HbLocalization.EnglishCulture;
                    using var restartedFactory = new StubSessionFactory();
                    using var restartedContext = new HbTreeContext(restartedFactory, "admin", string.Empty, restartedFactory.Login("admin", string.Empty));
                    using var restarted = new TreeMainForm(restartedContext, HbThemePreference.Light, settings, settings.Load().Language)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-3000, -3000),
                        ShowInTaskbar = false
                    };
                    restarted.Show();
                    System.Windows.Forms.Application.DoEvents();

                    var restartedMenu = Assert.Single(restarted.Controls.OfType<MenuStrip>());
                    Assert.Equal("File", Assert.IsType<ToolStripMenuItem>(restartedMenu.Items[0]).Text);
                    Assert.Equal("View", Assert.IsType<ToolStripMenuItem>(restartedMenu.Items[1]).Text);
                    Assert.Equal("HomeBuh 3.0 — tree", restarted.Text);
                    var restartedLanguageMenu = Assert.IsType<ToolStripMenuItem>(
                        Assert.IsType<ToolStripMenuItem>(restartedMenu.Items[1]).DropDownItems[1]);
                    Assert.Equal("Language", restartedLanguageMenu.Text);
                    Assert.True(Assert.IsType<ToolStripMenuItem>(restartedLanguageMenu.DropDownItems[2]).Checked);
                }
                finally
                {
                    CultureInfo.CurrentUICulture = savedUi;
                    HbThemeManager.Apply(HbThemePreference.System);
                    if (Directory.Exists(dir))
                    {
                        Directory.Delete(dir, recursive: true);
                    }
                }
            });
        }
    }
}

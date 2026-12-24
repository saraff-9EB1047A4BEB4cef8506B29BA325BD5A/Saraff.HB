using System.Drawing;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Theming;
using HB.Contracts;
using HB.Domain;
using WeifenLuo.WinFormsUI.Docking;
using Xunit;

namespace HB.Client.Tree.Tests
{
    [Collection(ThemeTestCollection.Name)]
    public sealed partial class ThemeSmokeTests
    {
        private static readonly object InitGate = new();
        private static bool _initialized;

        [Fact]
        public void ImageProvider_BuildsDistinctLightAndDarkIcons()
        {
            RunSta(() =>
            {
                using var light = HbImageProvider.Build(HbThemePalette.Light);
                using var dark = HbImageProvider.Build(HbThemePalette.Dark);

                Assert.Equal(24, HbImageProvider.BaseIconSize);
                Assert.Equal(24, HbImageProvider.GetIconSize(96));
                Assert.Equal(30, HbImageProvider.GetIconSize(120));
                Assert.Equal(36, HbImageProvider.GetIconSize(144));
                Assert.Equal(new Size(24, 24), light.ImageSize);
                Assert.Equal(new Size(24, 24), dark.ImageSize);
                Assert.Equal(HbImageProvider.Keys.Count, light.Images.Count);
                Assert.Equal(light.Images.Count, dark.Images.Count);
                var lightTones = HbImageProvider.GetToneColors(HbThemePalette.Light).Select(c => c.ToArgb() & 0xFFFFFF).ToHashSet();
                var darkTones = HbImageProvider.GetToneColors(HbThemePalette.Dark).Select(c => c.ToArgb() & 0xFFFFFF).ToHashSet();
                Assert.True(lightTones.SetEquals(new[] { 0x202020, 0x0052B0, 0x0B6E0B, 0xB42318, 0x8F5200 }));
                Assert.True(darkTones.SetEquals(new[] { 0xF2F2F2, 0x5CC8FF, 0x7EE787, 0xFF7A7A, 0xFFD43B }));
                var lightColors = new HashSet<int>();
                var darkColors = new HashSet<int>();

                foreach (var key in HbImageProvider.Keys)
                {
                    Assert.NotNull(light.Images[key]);
                    Assert.NotNull(dark.Images[key]);
                    using var lightIcon = new Bitmap(light.Images[key]!);
                    using var darkIcon = new Bitmap(dark.Images[key]!);
                    CollectColors(lightIcon, lightColors);
                    CollectColors(darkIcon, darkColors);
                    Assert.Equal(24, lightIcon.Width);
                    Assert.Equal(24, lightIcon.Height);
                    Assert.Equal(24, darkIcon.Width);
                    Assert.Equal(24, darkIcon.Height);
                    Assert.True(CountPixels(lightIcon, PixelAlpha.AnyVisible) > 0, $"{key}: light icon is empty");
                    Assert.True(CountPixels(darkIcon, PixelAlpha.AnyVisible) > 0, $"{key}: dark icon is empty");
                    Assert.True(CountPixels(lightIcon, PixelAlpha.Transparent) > 0, $"{key}: light icon has no transparent background");
                    Assert.True(CountPixels(darkIcon, PixelAlpha.Transparent) > 0, $"{key}: dark icon has no transparent background");
                }

                AssertTonePalette(lightColors, lightTones, "light");
                AssertTonePalette(darkColors, darkTones, "dark");
                using var lightReports = new Bitmap(light.Images[HbIcons.Reports]!);
                using var darkReports = new Bitmap(dark.Images[HbIcons.Reports]!);
                Assert.True(CountPixels(lightReports, PixelAlpha.Partial) > 0, "reports icon is not antialiased");
                Assert.NotEqual(IconSignature(lightReports), IconSignature(darkReports));
                using var profits = new Bitmap(light.Images[HbIcons.Profits]!);
                Assert.NotEqual(IconSignature(lightReports), IconSignature(profits));

                using var scaled = HbImageProvider.Build(HbThemePalette.Light, 144);
                Assert.Equal(new Size(36, 36), scaled.ImageSize);
                using var scaledReports = new Bitmap(scaled.Images[HbIcons.Reports]!);
                Assert.Equal(36, scaledReports.Width);
                Assert.Equal(36, scaledReports.Height);
                Assert.True(CountPixels(scaledReports, PixelAlpha.AnyVisible) > 0);
            });
        }

        private enum PixelAlpha
        {
            Transparent,
            Partial,
            AnyVisible
        }

        private static int CountPixels(Bitmap bitmap, PixelAlpha kind)
        {
            var count = 0;
            for (var y = 0; y < bitmap.Height; y++)
            {
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var alpha = bitmap.GetPixel(x, y).A;
                    var match = kind switch
                    {
                        PixelAlpha.Transparent => alpha == 0,
                        PixelAlpha.Partial => alpha > 0 && alpha < 255,
                        _ => alpha > 0
                    };
                    if (match)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        private static void CollectColors(Bitmap bitmap, HashSet<int> colors)
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var pixel = bitmap.GetPixel(x, y);
                    if (pixel.A == 255)
                    {
                        colors.Add(pixel.ToArgb() & 0xFFFFFF);
                    }
                }
            }
        }

        private static void AssertTonePalette(HashSet<int> pixels, HashSet<int> tones, string theme)
        {
            var used = new HashSet<int>();
            foreach (var rgb in pixels)
            {
                var tone = tones.FirstOrDefault(t => ColorDistance(rgb, t) <= 12);
                Assert.True(tone != 0, $"{theme}: icon color #{rgb:X6} is not in the palette");
                used.Add(tone);
            }

            Assert.True(tones.SetEquals(used), $"{theme}: used {used.Count} of {tones.Count} palette tones");
        }

        private static int ColorDistance(int left, int right)
        {
            var distance = 0;
            for (var shift = 0; shift < 24; shift += 8)
            {
                distance += Math.Abs(((left >> shift) & 0xFF) - ((right >> shift) & 0xFF));
            }

            return distance;
        }

        private static string IconSignature(Bitmap bitmap)
        {
            var pixels = new List<string>();
            for (var y = 0; y < bitmap.Height; y++)
            {
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var pixel = bitmap.GetPixel(x, y);
                    if (pixel.A > 0)
                    {
                        pixels.Add(pixel.ToArgb().ToString("X8"));
                    }
                }
            }

            return string.Join(",", pixels);
        }

        [Fact]
        public void ThemeManager_Apply_SwitchesColorModeAndPalette()
        {
            RunSta(() =>
            {
                try
                {
                    HbThemeManager.Apply(HbThemePreference.Dark);
                    Assert.True(HbThemeManager.IsDark);
                    Assert.True(HbThemeManager.Palette.IsDark);
                    Assert.Equal(HbThemePreference.Dark, HbThemeManager.Preference);
                    Assert.IsType<VS2026DarkTheme>(HbThemeManager.CreateDockTheme());

                    HbThemeManager.Apply(HbThemePreference.Light);
                    Assert.False(HbThemeManager.IsDark);
                    Assert.False(HbThemeManager.Palette.IsDark);
                    Assert.Equal(HbThemePreference.Light, HbThemeManager.Preference);
                    Assert.IsType<VS2026LightTheme>(HbThemeManager.CreateDockTheme());

                    HbThemeManager.Apply(HbThemePreference.System);
                    Assert.Equal(HbThemePreference.System, HbThemeManager.Preference);
                    Assert.Equal(System.Windows.Forms.Application.IsDarkModeEnabled, HbThemeManager.IsDark);
                    Assert.Equal(HbThemeManager.IsDark, HbThemeManager.Palette.IsDark);
                }
                finally
                {
                    HbThemeManager.Apply(HbThemePreference.System);
                }
            });
        }

        [Fact]
        public void Forms_CreateInDarkTheme()
        {
            RunSta(() =>
            {
                HbThemeManager.Apply(HbThemePreference.Dark);
                try
                {
                    using var factory = new StubSessionFactory();
                    using var login = new TreeLoginForm(factory, "admin", string.Empty);
                    using var period = new HbPeriodDialog(new HbPeriod());
                    using var find = new HbExpenseFindDialog(Array.Empty<Account>());
                    using var expense = new AddExpenseForm(Array.Empty<Account>(), DateTime.Today, _ => null);
                    using var profit = new AddProfitForm(Array.Empty<Account>(), DateTime.Today, null, _ => { }, (_, _) => throw new NotSupportedException());
                    using var currency = new CurrencyOperationForm(DateTime.Today, Array.Empty<Account>(), null, Array.Empty<Account>(), null, _ => { }, (_, _) => throw new NotSupportedException());
                    using var deposit = new DepositOperationForm(Array.Empty<Account>(), DateTime.Today, null, _ => { }, (_, _) => throw new NotSupportedException());
                    using var liability = new LiabilityOperationForm(Array.Empty<Account>(), DateTime.Today, null, _ => { }, (_, _, _) => throw new NotSupportedException());
                    using var acl = new AclGrantDialog(Array.Empty<AclGrantDialog.SubjectOption>(), Array.Empty<AclGrantDialog.TablespaceOption>());
                    using var changePassword = new ChangePasswordDialog();

                    foreach (var form in new Form[] { login, period, find, expense, profit, currency, deposit, liability, acl, changePassword })
                    {
                        Assert.False(form.IsDisposed);
                        Assert.True(form.BackColor.GetBrightness() < 0.5f, $"{form.GetType().Name} background is not dark");
                    }
                }
                finally
                {
                    HbThemeManager.Apply(HbThemePreference.System);
                }
            });
        }

        [Fact]
        public void TreeMainForm_SwitchesThemeAndPersistsSetting()
        {
            RunSta(() =>
            {
                var dir = Path.Combine(Path.GetTempPath(), "hb-tree-theme-" + Guid.NewGuid().ToString("N"));
                var settingsPath = Path.Combine(dir, "ui-settings.json");
                try
                {
                    HbThemeManager.Apply(HbThemePreference.Light);
                    var settings = new UiSettingsService(settingsPath);
                    using var factory = new StubSessionFactory();
                    using var context = new HbTreeContext(factory, "admin", string.Empty, factory.Login("admin", string.Empty));
                    using var form = new TreeMainForm(context, HbThemePreference.Light, settings)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-3000, -3000),
                        ShowInTaskbar = false
                    };

                    form.Show();
                    System.Windows.Forms.Application.DoEvents();

                    var menu = Assert.Single(form.Controls.OfType<MenuStrip>());
                    var dockPanel = Assert.Single(form.Controls.OfType<DockPanel>());
                    Assert.True(dockPanel.Top >= menu.Height);
                    Assert.IsType<VS2026LightTheme>(dockPanel.Theme);

                    var fileMenu = Assert.IsType<ToolStripMenuItem>(menu.Items[0]);
                    Assert.Equal("Файл", fileMenu.Text);
                    var changePasswordItem = Assert.IsType<ToolStripMenuItem>(Assert.Single(fileMenu.DropDownItems));
                    Assert.Equal("Изменить пароль…", changePasswordItem.Text);
                    Assert.True(changePasswordItem.Enabled);
                    var viewMenu = Assert.IsType<ToolStripMenuItem>(menu.Items[1]);
                    Assert.Equal("Вид", viewMenu.Text);
                    var themeMenu = Assert.IsType<ToolStripMenuItem>(viewMenu.DropDownItems[0]);
                    var systemItem = Assert.IsType<ToolStripMenuItem>(themeMenu.DropDownItems[0]);
                    var lightItem = Assert.IsType<ToolStripMenuItem>(themeMenu.DropDownItems[1]);
                    var darkItem = Assert.IsType<ToolStripMenuItem>(themeMenu.DropDownItems[2]);
                    Assert.True(lightItem.Checked);

                    darkItem.PerformClick();
                    System.Windows.Forms.Application.DoEvents();

                    Assert.True(HbThemeManager.IsDark);
                    Assert.Equal(HbThemePreference.Dark, settings.Load().Theme);
                    Assert.True(darkItem.Checked);
                    Assert.True(form.BackColor.GetBrightness() < 0.5f);
                    Assert.True(menu.BackColor.GetBrightness() < 0.5f);
                    dockPanel = Assert.Single(form.Controls.OfType<DockPanel>());
                    Assert.IsType<VS2026DarkTheme>(dockPanel.Theme);
                    var tree = Assert.Single(form.Controls.OfType<DockPanel>().Single().Contents.OfType<DockContent>())
                        .Controls.OfType<HbTreeControl>().Single();
                    var list = Assert.Single(tree.Controls.OfType<ListView>());
                    Assert.Equal(HbThemePalette.Dark.Surface, list.BackColor);
                    Assert.Equal(HbThemePalette.Dark.TextPrimary, list.ForeColor);

                    lightItem.PerformClick();
                    System.Windows.Forms.Application.DoEvents();

                    Assert.False(HbThemeManager.IsDark);
                    Assert.Equal(HbThemePreference.Light, settings.Load().Theme);
                    Assert.True(lightItem.Checked);
                    dockPanel = Assert.Single(form.Controls.OfType<DockPanel>());
                    Assert.IsType<VS2026LightTheme>(dockPanel.Theme);
                    Assert.True(dockPanel.Top >= menu.Height);

                    systemItem.PerformClick();
                    System.Windows.Forms.Application.DoEvents();
                    Assert.Equal(HbThemePreference.System, settings.Load().Theme);
                    Assert.True(systemItem.Checked);
                }
                finally
                {
                    HbThemeManager.Apply(HbThemePreference.System);
                    if (Directory.Exists(dir))
                    {
                        Directory.Delete(dir, recursive: true);
                    }
                }
            });
        }

        internal static void RunSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    EnsureWinFormsInitialized();
                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (error is not null)
            {
                throw new Exception("STA test failed: " + error.Message, error);
            }
        }

        private static void EnsureWinFormsInitialized()
        {
            lock (InitGate)
            {
                if (!_initialized)
                {
                    System.Windows.Forms.Application.EnableVisualStyles();
                    System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
                    _initialized = true;
                }
                else
                {
                    System.Windows.Forms.Application.EnableVisualStyles();
                }
            }
        }

        internal sealed class StubSessionFactory : IHbSessionFactory
        {
            public IHbSession Open(string userName, string password, string tablespace)
                => throw new NotSupportedException();

            public IHbSession OpenTrusted(string userName, string tablespace)
                => throw new NotSupportedException();

            public LoginInfo Login(string userName, string password)
                => new() { Roles = new List<string>(), Tablespaces = new List<string>() };

            public object GetSystemService(Type serviceType)
                => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }
    }
}

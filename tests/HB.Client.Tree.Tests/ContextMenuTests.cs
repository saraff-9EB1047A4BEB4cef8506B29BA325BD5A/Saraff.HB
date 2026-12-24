using System.Drawing;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Commands;
using HB.Contracts;
using Xunit;

namespace HB.Client.Tree.Tests
{
    [Collection(ThemeTestCollection.Name)]
    public sealed class ContextMenuTests
    {
        private static readonly object InitGate = new();
        private static bool _initialized;

        [Fact]
        public void ContextMenu_AddsIconsAndSeparatesFixedItems()
        {
            RunSta(() =>
            {
                using var factory = new StubSessionFactory();
                using var context = new HbTreeContext(factory, "admin", string.Empty, factory.Login("admin", string.Empty));
                var node = new TestNode("Узел", new HbTreeNodeCommand[] { new RefreshCommand(), new PeriodCommand() });
                using var tree = new HbTreeControl(new StubDockService());
                tree.LoadTree(context, node);

                using var menu = tree.BuildContextMenu(node);
                var items = menu.Items.Cast<ToolStripItem>().ToList();
                Assert.Equal("Обновить", items[0].Text);
                Assert.Equal("Период…", items[1].Text);
                Assert.IsType<ToolStripSeparator>(items[2]);
                Assert.Equal("Копировать полный путь", items[3].Text);
                Assert.Equal("Открыть в новом окне", items[4].Text);
                Assert.Equal(5, items.Count);

                foreach (var item in items.OfType<ToolStripMenuItem>())
                {
                    Assert.NotNull(item.Image);
                }

                var period = Assert.IsType<ToolStripMenuItem>(items[1]);
                Assert.NotNull(period.Image);
                Assert.All(period.DropDownItems.OfType<ToolStripMenuItem>(), item => Assert.NotNull(item.Image));
                foreach (var group in period.DropDownItems.OfType<ToolStripMenuItem>())
                {
                    Assert.All(group.DropDownItems.OfType<ToolStripMenuItem>(), item => Assert.NotNull(item.Image));
                }
            });
        }

        [Fact]
        public void ContextMenu_OmitsSeparatorWhenThereAreNoCommands()
        {
            RunSta(() =>
            {
                using var tree = new HbTreeControl();
                var node = new TestNode("Узел", Array.Empty<HbTreeNodeCommand>());
                using var menu = tree.BuildContextMenu(node);
                var items = menu.Items.Cast<ToolStripItem>().ToList();
                Assert.Equal("Копировать полный путь", Assert.Single(items).Text);
                Assert.NotNull(((ToolStripMenuItem)items[0]).Image);
            });
        }

        [Fact]
        public void MenuIcon_RendersInCurrentThemeSize()
        {
            RunSta(() =>
            {
                var size = System.Windows.Forms.SystemInformation.SmallIconSize.Width;
                var light = HbImageProvider.GetMenuIcon(HbIcons.CopyPath, size, Theming.HbThemePalette.Light);
                var dark = HbImageProvider.GetMenuIcon(HbIcons.CopyPath, size, Theming.HbThemePalette.Dark);
                using var lightBitmap = new Bitmap(light);
                using var darkBitmap = new Bitmap(dark);
                Assert.Equal(size, lightBitmap.Width);
                Assert.Equal(size, lightBitmap.Height);
                var lightColors = CollectOpaqueColors(lightBitmap);
                var darkColors = CollectOpaqueColors(darkBitmap);
                Assert.NotEmpty(lightColors);
                Assert.NotEmpty(darkColors);
                Assert.False(lightColors.SetEquals(darkColors));

                static HashSet<int> CollectOpaqueColors(Bitmap bitmap)
                {
                    var colors = new HashSet<int>();
                    for (var y = 0; y < bitmap.Height; y++)
                    {
                        for (var x = 0; x < bitmap.Width; x++)
                        {
                            var pixel = bitmap.GetPixel(x, y);
                            if (pixel.A > 0)
                            {
                                colors.Add(pixel.ToArgb() & 0xFFFFFF);
                            }
                        }
                    }

                    return colors;
                }
            });
        }

        private sealed class TestNode : HbTreeNode
        {
            private readonly string _name;
            private readonly IEnumerable<HbTreeNodeCommand> _commands;

            public TestNode(string name, IEnumerable<HbTreeNodeCommand> commands)
            {
                _name = name;
                _commands = commands;
            }

            public override string Name => _name;

            public override IEnumerable<HbTreeNodeCommand> Commands => _commands;
        }

        private sealed class StubDockService : IHbDockService
        {
            public void OpenNode(IHbTreeNode node, IHbTreeContext context)
            {
            }
        }

        private sealed class StubSessionFactory : IHbSessionFactory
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

        private static void RunSta(Action action)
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
    }
}

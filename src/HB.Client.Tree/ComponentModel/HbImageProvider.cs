using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using FluentIcons.Common;
using FluentIcons.WinForms;
using HB.Client.Tree.Theming;
using HB.Domain;
using FluentIconKind = FluentIcons.Common.Icon;

namespace HB.Client.Tree.ComponentModel
{
    public static class HbIcons
    {
        public const string Default = "default";
        public const string App = "app";
        public const string Databases = "databases";
        public const string Tablespace = "tablespace";
        public const string Expenses = "expenses";
        public const string Profits = "profits";
        public const string CurrencyOps = "currency-ops";
        public const string Deposits = "deposits";
        public const string Liabilities = "liabilities";
        public const string ExpenseItem = "expense-item";
        public const string ProfitItem = "profit-item";
        public const string Group = "group";
        public const string Year = "year";
        public const string Month = "month";
        public const string Date = "date";
        public const string Operation = "operation";
        public const string CurOpBuy = "cur-op-buy";
        public const string CurOpSell = "cur-op-sell";
        public const string CurOpDenomination = "cur-op-denomination";
        public const string DepOpTopUp = "dep-op-topup";
        public const string DepOpInterest = "dep-op-interest";
        public const string DepOpWithdrawal = "dep-op-withdrawal";
        public const string LiabOpPayable = "liab-op-payable";
        public const string LiabOpPayableRepay = "liab-op-payable-repay";
        public const string LiabOpReceivable = "liab-op-receivable";
        public const string LiabOpReceivableRepay = "liab-op-receivable-repay";
        public const string Reports = "reports";
        public const string ReportItem = "report-item";
        public const string Olap = "olap";
        public const string Currencies = "currencies";
        public const string Provider = "provider";
        public const string Rate = "rate";
        public const string Admin = "admin";
        public const string User = "user";
        public const string Command = "command";
        public const string Add = "add";
        public const string Edit = "edit";
        public const string Delete = "delete";
        public const string Refresh = "refresh";
        public const string Period = "period";
        public const string Balances = "balances";
        public const string CopyPath = "copy-path";
        public const string OpenInNewWindow = "open-new-window";
        public const string Search = "search";
        public const string PasswordReset = "password-reset";
        public const string Enable = "enable";
        public const string Disable = "disable";
        public const string PeriodCurrent = "period-current";
        public const string PeriodPrevious = "period-previous";
        public const string PeriodBeforeLast = "period-before-last";
        public const string PeriodDay = "period-day";
        public const string PeriodMonth = "period-month";
        public const string PeriodQuarter = "period-quarter";
        public const string PeriodYear = "period-year";
        public const string PeriodCustom = "period-custom";
        public const string Properties = "properties";
        public const string DepositItem = "deposit-item";
        public const string Debtor = "debtor";
        public const string Creditor = "creditor";
        public const string Move = "move";
        public const string Merge = "merge";

        public static string For(OperationKind kind) => kind switch
        {
            OperationKind.Purchase => CurOpBuy,
            OperationKind.Sale => CurOpSell,
            OperationKind.Conversion => CurrencyOps,
            OperationKind.Denomination => CurOpDenomination,
            OperationKind.DepositTopUp => DepOpTopUp,
            OperationKind.DepositInterest => DepOpInterest,
            OperationKind.DepositWithdrawal => DepOpWithdrawal,
            OperationKind.Payable => LiabOpPayable,
            OperationKind.PayableRepayment => LiabOpPayableRepay,
            OperationKind.Receivable => LiabOpReceivable,
            OperationKind.ReceivableRepayment => LiabOpReceivableRepay,
            _ => Operation
        };
    }

    public static class HbImageProvider
    {
        internal const int BaseIconSize = 24;

        private const double InkFraction = 0.88;

        private enum Tone
        {
            Neutral,
            Accent,
            Positive,
            Critical,
            Caution
        }

        private static readonly Dictionary<string, FluentIconKind> Specs = new()
        {
            [HbIcons.Default] = FluentIconKind.Document,
            [HbIcons.App] = FluentIconKind.Home,
            [HbIcons.Databases] = FluentIconKind.Database,
            [HbIcons.Tablespace] = FluentIconKind.CoinMultiple,
            [HbIcons.Expenses] = FluentIconKind.ArrowTrendingDown,
            [HbIcons.Profits] = FluentIconKind.ArrowTrending,
            [HbIcons.CurrencyOps] = FluentIconKind.ArrowSwap,
            [HbIcons.Deposits] = FluentIconKind.Savings,
            [HbIcons.Liabilities] = FluentIconKind.Receipt,
            [HbIcons.ExpenseItem] = FluentIconKind.Tag,
            [HbIcons.ProfitItem] = FluentIconKind.Tag,
            [HbIcons.Group] = FluentIconKind.Folder,
            [HbIcons.Year] = FluentIconKind.Calendar,
            [HbIcons.Month] = FluentIconKind.CalendarMonth,
            [HbIcons.Date] = FluentIconKind.Calendar,
            [HbIcons.Operation] = FluentIconKind.DocumentBulletList,
            [HbIcons.CurOpBuy] = FluentIconKind.ArrowImport,
            [HbIcons.CurOpSell] = FluentIconKind.ArrowExport,
            [HbIcons.CurOpDenomination] = FluentIconKind.ArrowSync,
            [HbIcons.DepOpTopUp] = FluentIconKind.ArrowCircleUp,
            [HbIcons.DepOpInterest] = FluentIconKind.TextPercent,
            [HbIcons.DepOpWithdrawal] = FluentIconKind.ArrowCircleDown,
            [HbIcons.LiabOpPayable] = FluentIconKind.ArrowDownLeft,
            [HbIcons.LiabOpPayableRepay] = FluentIconKind.ArrowUpRight,
            [HbIcons.LiabOpReceivable] = FluentIconKind.ArrowUpRight,
            [HbIcons.LiabOpReceivableRepay] = FluentIconKind.ArrowDownLeft,
            [HbIcons.Reports] = FluentIconKind.ChartMultiple,
            [HbIcons.ReportItem] = FluentIconKind.DocumentText,
            [HbIcons.Olap] = FluentIconKind.CubeMultiple,
            [HbIcons.Currencies] = FluentIconKind.CurrencyDollarEuro,
            [HbIcons.Provider] = FluentIconKind.Server,
            [HbIcons.Rate] = FluentIconKind.ArrowTrendingLines,
            [HbIcons.Admin] = FluentIconKind.Settings,
            [HbIcons.User] = FluentIconKind.Person,
            [HbIcons.Command] = FluentIconKind.Play,
            [HbIcons.Add] = FluentIconKind.Add,
            [HbIcons.Edit] = FluentIconKind.Edit,
            [HbIcons.Delete] = FluentIconKind.Delete,
            [HbIcons.Refresh] = FluentIconKind.ArrowClockwise,
            [HbIcons.Period] = FluentIconKind.CalendarClock,
            [HbIcons.Balances] = FluentIconKind.Scales,
            [HbIcons.CopyPath] = FluentIconKind.Copy,
            [HbIcons.OpenInNewWindow] = FluentIconKind.WindowNew,
            [HbIcons.Search] = FluentIconKind.Search,
            [HbIcons.PasswordReset] = FluentIconKind.KeyReset,
            [HbIcons.Enable] = FluentIconKind.ToggleRight,
            [HbIcons.Disable] = FluentIconKind.ToggleLeft,
            [HbIcons.PeriodCurrent] = FluentIconKind.CalendarToday,
            [HbIcons.PeriodPrevious] = FluentIconKind.CalendarArrowCounterclockwise,
            [HbIcons.PeriodBeforeLast] = FluentIconKind.History,
            [HbIcons.PeriodDay] = FluentIconKind.CalendarDay,
            [HbIcons.PeriodMonth] = FluentIconKind.CalendarMonth,
            [HbIcons.PeriodQuarter] = FluentIconKind.CalendarWorkWeek,
            [HbIcons.PeriodYear] = FluentIconKind.Calendar,
            [HbIcons.PeriodCustom] = FluentIconKind.CalendarEdit,
            [HbIcons.Properties] = FluentIconKind.DocumentEdit,
            [HbIcons.DepositItem] = FluentIconKind.Money,
            [HbIcons.Debtor] = FluentIconKind.PersonArrowRight,
            [HbIcons.Creditor] = FluentIconKind.PersonArrowLeft,
            [HbIcons.Move] = FluentIconKind.FolderArrowRight,
            [HbIcons.Merge] = FluentIconKind.BranchForkLink,
        };

        private static readonly Dictionary<string, Tone> Tones = new()
        {
            [HbIcons.Default] = Tone.Neutral,
            [HbIcons.App] = Tone.Neutral,
            [HbIcons.Databases] = Tone.Neutral,
            [HbIcons.Tablespace] = Tone.Neutral,
            [HbIcons.Expenses] = Tone.Critical,
            [HbIcons.Profits] = Tone.Positive,
            [HbIcons.CurrencyOps] = Tone.Caution,
            [HbIcons.Deposits] = Tone.Positive,
            [HbIcons.Liabilities] = Tone.Critical,
            [HbIcons.ExpenseItem] = Tone.Critical,
            [HbIcons.ProfitItem] = Tone.Positive,
            [HbIcons.Group] = Tone.Neutral,
            [HbIcons.Year] = Tone.Neutral,
            [HbIcons.Month] = Tone.Neutral,
            [HbIcons.Date] = Tone.Neutral,
            [HbIcons.Operation] = Tone.Neutral,
            [HbIcons.CurOpBuy] = Tone.Caution,
            [HbIcons.CurOpSell] = Tone.Caution,
            [HbIcons.CurOpDenomination] = Tone.Caution,
            [HbIcons.DepOpTopUp] = Tone.Positive,
            [HbIcons.DepOpInterest] = Tone.Positive,
            [HbIcons.DepOpWithdrawal] = Tone.Positive,
            [HbIcons.LiabOpPayable] = Tone.Critical,
            [HbIcons.LiabOpPayableRepay] = Tone.Critical,
            [HbIcons.LiabOpReceivable] = Tone.Positive,
            [HbIcons.LiabOpReceivableRepay] = Tone.Positive,
            [HbIcons.Reports] = Tone.Accent,
            [HbIcons.ReportItem] = Tone.Neutral,
            [HbIcons.Olap] = Tone.Accent,
            [HbIcons.Currencies] = Tone.Caution,
            [HbIcons.Provider] = Tone.Neutral,
            [HbIcons.Rate] = Tone.Caution,
            [HbIcons.Admin] = Tone.Neutral,
            [HbIcons.User] = Tone.Neutral,
            [HbIcons.Command] = Tone.Neutral,
            [HbIcons.Add] = Tone.Neutral,
            [HbIcons.Edit] = Tone.Neutral,
            [HbIcons.Delete] = Tone.Critical,
            [HbIcons.Refresh] = Tone.Neutral,
            [HbIcons.Period] = Tone.Neutral,
            [HbIcons.Balances] = Tone.Accent,
            [HbIcons.CopyPath] = Tone.Neutral,
            [HbIcons.OpenInNewWindow] = Tone.Neutral,
            [HbIcons.Search] = Tone.Neutral,
            [HbIcons.PasswordReset] = Tone.Neutral,
            [HbIcons.Enable] = Tone.Positive,
            [HbIcons.Disable] = Tone.Caution,
            [HbIcons.PeriodCurrent] = Tone.Neutral,
            [HbIcons.PeriodPrevious] = Tone.Neutral,
            [HbIcons.PeriodBeforeLast] = Tone.Neutral,
            [HbIcons.PeriodDay] = Tone.Neutral,
            [HbIcons.PeriodMonth] = Tone.Neutral,
            [HbIcons.PeriodQuarter] = Tone.Neutral,
            [HbIcons.PeriodYear] = Tone.Neutral,
            [HbIcons.PeriodCustom] = Tone.Neutral,
            [HbIcons.Properties] = Tone.Neutral,
            [HbIcons.DepositItem] = Tone.Positive,
            [HbIcons.Debtor] = Tone.Positive,
            [HbIcons.Creditor] = Tone.Critical,
            [HbIcons.Move] = Tone.Neutral,
            [HbIcons.Merge] = Tone.Accent,
        };

        private static readonly Dictionary<Tone, Color> LightTones = new()
        {
            [Tone.Neutral] = Color.FromArgb(32, 32, 32),
            [Tone.Accent] = Color.FromArgb(0, 82, 176),
            [Tone.Positive] = Color.FromArgb(11, 110, 11),
            [Tone.Critical] = Color.FromArgb(180, 35, 24),
            [Tone.Caution] = Color.FromArgb(143, 82, 0),
        };

        private static readonly Dictionary<Tone, Color> DarkTones = new()
        {
            [Tone.Neutral] = Color.FromArgb(242, 242, 242),
            [Tone.Accent] = Color.FromArgb(92, 200, 255),
            [Tone.Positive] = Color.FromArgb(126, 231, 135),
            [Tone.Critical] = Color.FromArgb(255, 122, 122),
            [Tone.Caution] = Color.FromArgb(255, 212, 59),
        };

        internal static IReadOnlyCollection<string> Keys => Specs.Keys;

        internal static IReadOnlyCollection<Color> GetToneColors(HbThemePalette palette)
            => (palette.IsDark ? DarkTones : LightTones).Values;

        internal static int GetIconSize(int dpi)
            => Math.Max(1, (int)Math.Round(BaseIconSize * dpi / 96.0, MidpointRounding.AwayFromZero));

        private static readonly Dictionary<(string Key, int Size, bool Dark), Bitmap> MenuIcons = new();

        public static ImageList Build() => Build(HbThemeManager.Palette);

        public static ImageList Build(HbThemePalette palette) => Build(palette, 96);

        public static Image GetMenuIcon(string key, int size)
            => GetMenuIcon(key, size, HbThemeManager.Palette);

        internal static Image GetMenuIcon(string key, int size, HbThemePalette palette)
        {
            var pixelSize = Math.Max(1, size);
            var cacheKey = (key, pixelSize, palette.IsDark);
            lock (MenuIcons)
            {
                if (MenuIcons.TryGetValue(cacheKey, out var cached))
                {
                    return cached;
                }

                var icon = Specs.TryGetValue(key, out var spec) ? spec : Specs[HbIcons.Command];
                var tones = palette.IsDark ? DarkTones : LightTones;
                var color = tones[Tones.TryGetValue(key, out var tone) ? tone : Tone.Neutral];
                using var renderer = new IconRenderer(pixelSize);
                var bitmap = renderer.Render(icon, color);
                MenuIcons[cacheKey] = bitmap;
                return bitmap;
            }
        }

        public static ImageList Build(HbThemePalette palette, int dpi)
        {
            var size = GetIconSize(dpi);
            var tones = palette.IsDark ? DarkTones : LightTones;
            var list = new ImageList { ImageSize = new Size(size, size), ColorDepth = ColorDepth.Depth32Bit };
            using var renderer = new IconRenderer(size);
            foreach (var pair in Specs)
            {
                var color = tones[Tones.TryGetValue(pair.Key, out var tone) ? tone : Tone.Neutral];
                list.Images.Add(pair.Key, renderer.Render(pair.Value, color));
            }

            return list;
        }

        private static IconSize ResolveIconSize(int size) => size switch
        {
            <= 18 => IconSize.Size16,
            <= 22 => IconSize.Size20,
            <= 26 => IconSize.Size24,
            <= 30 => IconSize.Size28,
            <= 40 => IconSize.Size32,
            _ => IconSize.Size48
        };

        private sealed class IconRenderer : IDisposable
        {
            private readonly int _size;
            private readonly int _sourceSize;
            private readonly FluentIcon _icon;

            public IconRenderer(int size)
            {
                _size = size;
                _sourceSize = Math.Max(size * 2, 32);
                _icon = new FluentIcon
                {
                    IconSize = ResolveIconSize(size),
                    IconVariant = IconVariant.Regular,
                    FontSize = _sourceSize,
                    ForeColor = Color.Black,
                    BackColor = Color.White,
                    Size = new Size(_sourceSize, _sourceSize)
                };
            }

            public Bitmap Render(FluentIconKind icon, Color color)
            {
                _icon.Icon = icon;
                using var source = new Bitmap(_sourceSize, _sourceSize, PixelFormat.Format32bppArgb);
                _icon.DrawToBitmap(source, new Rectangle(0, 0, _sourceSize, _sourceSize));
                var bounds = MeasureInk(source);
                using var scaled = new Bitmap(_size, _size, PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(scaled))
                {
                    graphics.Clear(Color.White);
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using var attributes = new ImageAttributes();
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    if (bounds.IsEmpty)
                    {
                        graphics.DrawImage(source, new Rectangle(0, 0, _size, _size), 0, 0, _sourceSize, _sourceSize, GraphicsUnit.Pixel, attributes);
                    }
                    else
                    {
                        var scale = _size * InkFraction / Math.Max(1.0, Math.Max(bounds.Width, bounds.Height));
                        var centerX = bounds.Left + bounds.Width / 2.0;
                        var centerY = bounds.Top + bounds.Height / 2.0;
                        var destinationSize = (float)(_sourceSize * scale);
                        var destinationX = (float)(_size / 2.0 - centerX * scale);
                        var destinationY = (float)(_size / 2.0 - centerY * scale);
                        var destination = new[]
                        {
                            new PointF(destinationX, destinationY),
                            new PointF(destinationX + destinationSize, destinationY),
                            new PointF(destinationX, destinationY + destinationSize)
                        };
                        graphics.DrawImage(source, destination, new RectangleF(0, 0, _sourceSize, _sourceSize), GraphicsUnit.Pixel, attributes);
                    }
                }

                var result = new Bitmap(_size, _size, PixelFormat.Format32bppArgb);
                for (var y = 0; y < _size; y++)
                {
                    for (var x = 0; x < _size; x++)
                    {
                        var pixel = scaled.GetPixel(x, y);
                        var coverage = 255 - (pixel.R + pixel.G + pixel.B) / 3;
                        if (coverage > 0)
                        {
                            result.SetPixel(x, y, Color.FromArgb(coverage, color));
                        }
                    }
                }

                return result;
            }

            public void Dispose() => _icon.Dispose();

            private static Rectangle MeasureInk(Bitmap bitmap)
            {
                int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
                for (var y = 0; y < bitmap.Height; y++)
                {
                    for (var x = 0; x < bitmap.Width; x++)
                    {
                        var pixel = bitmap.GetPixel(x, y);
                        if ((pixel.R + pixel.G + pixel.B) / 3 < 250)
                        {
                            if (x < minX) minX = x;
                            if (y < minY) minY = y;
                            if (x > maxX) maxX = x;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                return maxX < 0 ? Rectangle.Empty : new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            }
        }
    }
}

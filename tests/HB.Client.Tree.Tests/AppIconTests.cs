using HB.Client.Tree.ComponentModel;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class AppIconTests
    {
        [Fact]
        public void EmbeddedAppIcon_LoadsFromAssemblyResource()
        {
            using var stream = typeof(HbAppIcon).Assembly.GetManifestResourceStream("HB.Client.Tree.Resources.app.ico");
            Assert.NotNull(stream);

            using var icon = HbAppIcon.Load();
            Assert.True(icon.Width > 0);
            Assert.True(icon.Height > 0);

            using var bitmap = icon.ToBitmap();
            var center = bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2);
            Assert.Equal(255, center.A);
        }
    }
}

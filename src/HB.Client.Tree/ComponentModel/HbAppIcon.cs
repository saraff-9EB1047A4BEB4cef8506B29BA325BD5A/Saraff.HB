using System.Reflection;

namespace HB.Client.Tree.ComponentModel
{
    public static class HbAppIcon
    {
        public static Icon Load()
        {
            var assembly = typeof(HbAppIcon).Assembly;
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(name => name.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase));
            if (resourceName is null)
            {
                return SystemIcons.Application;
            }

            using var stream = assembly.GetManifestResourceStream(resourceName);
            return stream is null ? SystemIcons.Application : new Icon(stream);
        }
    }
}

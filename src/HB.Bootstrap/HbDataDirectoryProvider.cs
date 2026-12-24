using System.ComponentModel;
using System.IO;

namespace HB.Bootstrap
{
    public interface IHbDataDirectoryProvider
    {
        string GetDataDirectory();
    }

    public sealed class HbDataDirectoryProvider : Component, IHbDataDirectoryProvider
    {
        private readonly string _directory;

        public HbDataDirectoryProvider(string? directory = null)
        {
            _directory = string.IsNullOrWhiteSpace(directory) ? DefaultDirectory : directory!;
        }

        public static string DefaultDirectory => Path.Combine(Path.GetTempPath(), "kilo", "hb-tablespaces");

        public string GetDataDirectory() => _directory;
    }
}

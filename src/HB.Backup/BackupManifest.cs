namespace HB.Backup
{
    public sealed class BackupManifest
    {
        public int SchemaVersion { get; set; } = 1;

        public string ProductVersion { get; set; } = "3.0";

        public DateTimeOffset CreatedAtUtc { get; set; }

        public string Scope { get; set; } = string.Empty;

        public string MachineName { get; set; } = string.Empty;

        public string SourceDataRoot { get; set; } = string.Empty;

        public bool SecretsIncluded { get; set; }

        public List<BackupManifestDatabase> Databases { get; set; } = new();

        public List<BackupManifestFile> Files { get; set; } = new();
    }

    public sealed class BackupManifestDatabase
    {
        public string Name { get; set; } = string.Empty;

        public string BackupFile { get; set; } = string.Empty;

        public long SizeBytes { get; set; }

        public string Sha256 { get; set; } = string.Empty;
    }

    public sealed class BackupManifestFile
    {
        public string RelativePath { get; set; } = string.Empty;

        public long SizeBytes { get; set; }

        public string Sha256 { get; set; } = string.Empty;
    }
}

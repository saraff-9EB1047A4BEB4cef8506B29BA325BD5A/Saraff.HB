using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HB.Backup
{
    public static class BackupArchive
    {
        public const int CurrentSchemaVersion = 1;
        public const string ManifestEntryName = "manifest.json";
        private const string DatabasePrefix = "HB_";
        private const int MaxConfigEntryBytes = 16 * 1024 * 1024;

        private static readonly HashSet<string> SensitivePropertyNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Key",
            "Password",
            "Pwd",
            "Secret",
            "ClientSecret",
            "ApiKey",
            "Token",
            "RefreshToken",
            "AccessToken",
            "Passphrase"
        };

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public static string SerializeManifest(BackupManifest manifest)
            => JsonSerializer.Serialize(manifest, Json);

        public static BackupManifest ParseManifest(string json)
        {
            var manifest = JsonSerializer.Deserialize<BackupManifest>(json, Json)
                ?? throw new InvalidOperationException("Манифест резервной копии пуст или повреждён.");
            if (manifest.SchemaVersion != CurrentSchemaVersion)
            {
                throw new InvalidOperationException($"Неподдерживаемая версия манифеста резервной копии: {manifest.SchemaVersion}.");
            }

            manifest.Databases ??= new List<BackupManifestDatabase>();
            manifest.Files ??= new List<BackupManifestFile>();
            return manifest;
        }

        public static BackupManifest ReadManifest(string archivePath)
        {
            if (!File.Exists(archivePath))
            {
                throw new InvalidOperationException("Архив резервной копии не найден: " + archivePath);
            }

            using var archive = ZipFile.OpenRead(archivePath);
            var manifestEntry = archive.GetEntry(ManifestEntryName)
                ?? throw new InvalidOperationException("В архиве отсутствует manifest.json.");
            using var reader = new StreamReader(manifestEntry.Open(), Encoding.UTF8);
            return ParseManifest(reader.ReadToEnd());
        }

        public static string Sha256File(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        public static string Sha256Bytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

        public static void Verify(string archivePath)
        {
            if (!File.Exists(archivePath))
            {
                throw new InvalidOperationException("Архив резервной копии не найден: " + archivePath);
            }

            try
            {
                using var archive = ZipFile.OpenRead(archivePath);
                var entries = ReadEntries(archive);
                if (!entries.TryGetValue(ManifestEntryName, out var manifestEntry))
                {
                    throw new InvalidOperationException("В архиве отсутствует manifest.json.");
                }

                string manifestJson;
                using (var reader = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                {
                    manifestJson = reader.ReadToEnd();
                }

                var manifest = ParseManifest(manifestJson);
                var expected = BuildExpectedEntries(manifest);
                RejectUnexpectedEntries(entries, expected);

                foreach (var database in manifest.Databases)
                {
                    VerifyEntry(entries, database.BackupFile, database.Sha256, database.SizeBytes, "база данных " + database.Name);
                }

                foreach (var file in manifest.Files)
                {
                    VerifyEntry(entries, file.RelativePath, file.Sha256, file.SizeBytes, "файл " + file.RelativePath);
                }
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidOperationException("Архив резервной копии повреждён: " + ex.Message, ex);
            }
        }

        public static BackupManifest Extract(string archivePath, string destinationDirectory)
        {
            if (!File.Exists(archivePath))
            {
                throw new InvalidOperationException("Архив резервной копии не найден: " + archivePath);
            }

            try
            {
                using var archive = ZipFile.OpenRead(archivePath);
                var entries = ReadEntries(archive);
                if (!entries.TryGetValue(ManifestEntryName, out var manifestEntry))
                {
                    throw new InvalidOperationException("В архиве отсутствует manifest.json.");
                }

                string manifestJson;
                using (var reader = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                {
                    manifestJson = reader.ReadToEnd();
                }

                var manifest = ParseManifest(manifestJson);
                var expected = BuildExpectedEntries(manifest);
                RejectUnexpectedEntries(entries, expected);

                Directory.CreateDirectory(destinationDirectory);
                var destinationRoot = Path.GetFullPath(destinationDirectory)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

                foreach (var item in expected)
                {
                    if (!entries.TryGetValue(item.Key, out var entry))
                    {
                        throw new InvalidOperationException("В архиве отсутствует запись для «" + item.Value.Description + "»: " + item.Value.RelativePath);
                    }

                    if (entry.Length != item.Value.SizeBytes)
                    {
                        throw new InvalidOperationException("Размер записи не совпадает с манифестом: " + item.Value.Description);
                    }

                    var target = Path.GetFullPath(Path.Combine(destinationDirectory, item.Key.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("Недопустимый путь в архиве: " + item.Value.RelativePath);
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    string actual;
                    using (var input = entry.Open())
                    using (var output = File.Create(target))
                    using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                    {
                        var buffer = new byte[81920];
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            hash.AppendData(buffer, 0, read);
                            output.Write(buffer, 0, read);
                        }

                        actual = Convert.ToHexString(hash.GetHashAndReset());
                    }

                    if (!string.Equals(actual, item.Value.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("Контрольная сумма записи не совпадает с манифестом: " + item.Value.Description);
                    }
                }

                return manifest;
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidOperationException("Архив резервной копии повреждён: " + ex.Message, ex);
            }
        }

        public static byte[]? ReadEntryBytes(string archivePath, string entryName)
        {
            ValidateEntryName(entryName);
            if (!File.Exists(archivePath))
            {
                throw new InvalidOperationException("Архив резервной копии не найден: " + archivePath);
            }

            using var archive = ZipFile.OpenRead(archivePath);
            var normalized = NormalizeEntryName(entryName);
            var entry = archive.Entries.FirstOrDefault(e => NormalizeEntryName(e.FullName) == normalized);
            if (entry is null)
            {
                return null;
            }

            if (entry.Length > MaxConfigEntryBytes)
            {
                throw new InvalidOperationException("Запись архива имеет недопустимый размер: " + entryName);
            }

            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }

        public static string ResolveSafePath(string rootDirectory, string relativePath)
        {
            ValidateEntryName(relativePath);
            var root = Path.GetFullPath(rootDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var target = Path.GetFullPath(Path.Combine(rootDirectory, NormalizeEntryName(relativePath).Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Недопустимый путь в архиве: " + relativePath);
            }

            return target;
        }

        public static string SanitizeServerConfig(string json)
        {
            var node = JsonNode.Parse(json) as JsonObject
                ?? throw new InvalidOperationException("Некорректный JSON конфигурации сервера.");
            RedactSensitive(node);
            return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }

        public static void ValidateDatabaseName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException("В манифесте не задано имя базы данных.");
            }

            if (name.Length > 128 || !name.StartsWith(DatabasePrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Недопустимое имя базы данных в манифесте: " + name);
            }

            foreach (var c in name)
            {
                if (!char.IsLetterOrDigit(c) && c != '_')
                {
                    throw new InvalidOperationException("Недопустимое имя базы данных в манифесте: " + name);
                }
            }
        }

        public static void ValidateEntryName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException("Пустое имя записи архива.");
            }

            var normalized = NormalizeEntryName(name);
            if (normalized.StartsWith('/') || normalized.Contains(':'))
            {
                throw new InvalidOperationException("Недопустимый путь в архиве: " + name);
            }

            foreach (var segment in normalized.Split('/'))
            {
                if (segment.Length == 0 || segment == "." || segment == "..")
                {
                    throw new InvalidOperationException("Недопустимый путь в архиве: " + name);
                }
            }
        }

        private static string NormalizeEntryName(string name) => name.Replace('\\', '/');

        private static Dictionary<string, ZipArchiveEntry> ReadEntries(ZipArchive archive)
        {
            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name) && NormalizeEntryName(entry.FullName).EndsWith("/", StringComparison.Ordinal))
                {
                    continue;
                }

                ValidateEntryName(entry.FullName);
                var normalized = NormalizeEntryName(entry.FullName);
                if (!entries.TryAdd(normalized, entry))
                {
                    throw new InvalidOperationException("Архив содержит повторяющуюся запись: " + entry.FullName);
                }
            }

            return entries;
        }

        private static Dictionary<string, ExpectedEntry> BuildExpectedEntries(BackupManifest manifest)
        {
            var expected = new Dictionary<string, ExpectedEntry>(StringComparer.Ordinal);
            foreach (var database in manifest.Databases)
            {
                ValidateDatabaseName(database.Name);
                ValidateEntryName(database.BackupFile);
                var key = NormalizeEntryName(database.BackupFile);
                if (!expected.TryAdd(key, new ExpectedEntry(database.BackupFile, database.Sha256, database.SizeBytes, "база данных " + database.Name)))
                {
                    throw new InvalidOperationException("Манифест содержит повторяющуюся запись: " + database.BackupFile);
                }
            }

            foreach (var file in manifest.Files)
            {
                ValidateEntryName(file.RelativePath);
                var key = NormalizeEntryName(file.RelativePath);
                if (!expected.TryAdd(key, new ExpectedEntry(file.RelativePath, file.Sha256, file.SizeBytes, "файл " + file.RelativePath)))
                {
                    throw new InvalidOperationException("Манифест содержит повторяющуюся запись: " + file.RelativePath);
                }
            }

            return expected;
        }

        private static void RejectUnexpectedEntries(Dictionary<string, ZipArchiveEntry> entries, Dictionary<string, ExpectedEntry> expected)
        {
            foreach (var name in entries.Keys)
            {
                if (name == ManifestEntryName)
                {
                    continue;
                }

                if (!expected.ContainsKey(name))
                {
                    throw new InvalidOperationException("Архив содержит неописанную в манифесте запись: " + name);
                }
            }
        }

        private static void RedactSensitive(JsonNode? node)
        {
            if (node is JsonObject obj)
            {
                var names = obj.Select(pair => pair.Key).ToList();
                foreach (var name in names)
                {
                    if (SensitivePropertyNames.Contains(name))
                    {
                        obj.Remove(name);
                        continue;
                    }

                    RedactSensitive(obj[name]);
                }
            }
            else if (node is JsonArray array)
            {
                foreach (var item in array)
                {
                    RedactSensitive(item);
                }
            }
        }

        private static void VerifyEntry(
            Dictionary<string, ZipArchiveEntry> entries,
            string entryName,
            string expectedSha256,
            long expectedSize,
            string description)
        {
            ValidateEntryName(entryName);
            var key = NormalizeEntryName(entryName);
            if (!entries.TryGetValue(key, out var entry))
            {
                throw new InvalidOperationException("В архиве отсутствует запись для «" + description + "»: " + entryName);
            }

            if (entry.Length != expectedSize)
            {
                throw new InvalidOperationException("Размер записи не совпадает с манифестом: " + description);
            }

            string actual;
            using (var stream = entry.Open())
            {
                actual = Convert.ToHexString(SHA256.HashData(stream));
            }

            if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Контрольная сумма записи не совпадает с манифестом: " + description);
            }
        }

        private sealed record ExpectedEntry(string RelativePath, string Sha256, long SizeBytes, string Description);
    }
}

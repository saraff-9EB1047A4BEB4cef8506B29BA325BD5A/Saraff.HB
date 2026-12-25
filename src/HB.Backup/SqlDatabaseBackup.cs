using System.Data;
using Microsoft.Data.SqlClient;

namespace HB.Backup
{
    public sealed class RestoreFileInfo
    {
        public string LogicalName { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;

        public string PhysicalName { get; set; } = string.Empty;
    }

    public static class SqlDatabaseBackup
    {
        public static List<string> ListDatabases(string masterConnectionString)
        {
            var result = new List<string>();
            using var connection = new SqlConnection(masterConnectionString);
            connection.Open();
            using var command = new SqlCommand(
                "SELECT name FROM sys.databases WHERE database_id > 4 AND state_desc = N'ONLINE' AND name LIKE N'HB[_]%' ORDER BY name",
                connection)
            {
                CommandTimeout = 60
            };
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(reader.GetString(0));
            }

            return result;
        }

        public static void BackupDatabase(string masterConnectionString, string database, string backupFile)
        {
            BackupArchive.ValidateDatabaseName(database);
            var directory = Path.GetDirectoryName(backupFile);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var connection = new SqlConnection(masterConnectionString);
            connection.Open();
            using var command = new SqlCommand(
                $"BACKUP DATABASE [{EscapeIdentifier(database)}] TO DISK = @path WITH COPY_ONLY, CHECKSUM, INIT, STATS = 25",
                connection)
            {
                CommandTimeout = 600
            };
            command.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = backupFile;
            command.ExecuteNonQuery();
        }

        public static void VerifyBackup(string masterConnectionString, string backupFile)
        {
            using var connection = new SqlConnection(masterConnectionString);
            connection.Open();
            VerifyBackupCore(connection, backupFile);
        }

        public static List<RestoreFileInfo> FileList(string masterConnectionString, string backupFile)
        {
            using var connection = new SqlConnection(masterConnectionString);
            connection.Open();
            return FileListCore(connection, backupFile);
        }

        public static void RestoreDatabase(string masterConnectionString, string backupFile, string database, string dataFile, string logFile)
        {
            BackupArchive.ValidateDatabaseName(database);
            var directory = Path.GetDirectoryName(dataFile);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var connection = new SqlConnection(masterConnectionString);
            connection.Open();

            var files = FileListCore(connection, backupFile);
            var dataFiles = files.Where(f => string.Equals(f.Type, "D", StringComparison.OrdinalIgnoreCase)).ToList();
            var logFiles = files.Where(f => string.Equals(f.Type, "L", StringComparison.OrdinalIgnoreCase)).ToList();
            if (dataFiles.Count == 0)
            {
                throw new InvalidOperationException($"В резервной копии базы данных «{database}» не найден файл данных.");
            }

            var moves = new List<string>();
            for (var i = 0; i < dataFiles.Count; i++)
            {
                var target = i == 0
                    ? dataFile
                    : Path.Combine(Path.GetDirectoryName(dataFile) ?? ".", database + "_" + i + ".ndf");
                moves.Add($"MOVE N'{EscapeLiteral(dataFiles[i].LogicalName)}' TO N'{EscapeLiteral(target)}'");
            }

            if (logFiles.Count > 0)
            {
                for (var i = 0; i < logFiles.Count; i++)
                {
                    var target = i == 0
                        ? logFile
                        : Path.Combine(Path.GetDirectoryName(logFile) ?? ".", database + "_log" + i + ".ldf");
                    moves.Add($"MOVE N'{EscapeLiteral(logFiles[i].LogicalName)}' TO N'{EscapeLiteral(target)}'");
                }
            }

            var existed = DatabaseExists(connection, database);
            if (existed)
            {
                using var single = new SqlCommand(
                    $"ALTER DATABASE [{EscapeIdentifier(database)}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE",
                    connection)
                {
                    CommandTimeout = 60
                };
                single.ExecuteNonQuery();
            }

            try
            {
                using var restore = new SqlCommand(
                    $"RESTORE DATABASE [{EscapeIdentifier(database)}] FROM DISK = @path WITH REPLACE, RECOVERY, {string.Join(", ", moves)}",
                    connection)
                {
                    CommandTimeout = 600
                };
                restore.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = backupFile;
                restore.ExecuteNonQuery();
            }
            catch
            {
                if (existed)
                {
                    TrySetMultiUser(connection, database);
                }

                throw;
            }

            if (existed)
            {
                SetMultiUser(connection, database);
            }
        }

        private static void SetMultiUser(SqlConnection connection, string database)
        {
            using var multi = new SqlCommand(
                $"ALTER DATABASE [{EscapeIdentifier(database)}] SET MULTI_USER",
                connection)
            {
                CommandTimeout = 60
            };
            try
            {
                multi.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Не удалось перевести базу данных «{database}» в многопользовательский режим: {ex.Message}", ex);
            }
        }

        private static void TrySetMultiUser(SqlConnection connection, string database)
        {
            try
            {
                SetMultiUser(connection, database);
            }
            catch
            {
            }
        }

        private static void VerifyBackupCore(SqlConnection connection, string backupFile)
        {
            if (connection.State != ConnectionState.Open)
            {
                connection.Open();
            }

            using var command = new SqlCommand("RESTORE VERIFYONLY FROM DISK = @path WITH CHECKSUM", connection)
            {
                CommandTimeout = 600
            };
            command.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = backupFile;
            command.ExecuteNonQuery();
        }

        private static List<RestoreFileInfo> FileListCore(SqlConnection connection, string backupFile)
        {
            using var command = new SqlCommand("RESTORE FILELISTONLY FROM DISK = @path", connection)
            {
                CommandTimeout = 600
            };
            command.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = backupFile;
            using var reader = command.ExecuteReader();
            var logicalIndex = reader.GetOrdinal("LogicalName");
            var typeIndex = reader.GetOrdinal("Type");
            var physicalIndex = reader.GetOrdinal("PhysicalName");
            var result = new List<RestoreFileInfo>();
            while (reader.Read())
            {
                result.Add(new RestoreFileInfo
                {
                    LogicalName = reader.IsDBNull(logicalIndex) ? string.Empty : reader.GetString(logicalIndex),
                    Type = reader.IsDBNull(typeIndex) ? string.Empty : reader.GetString(typeIndex),
                    PhysicalName = reader.IsDBNull(physicalIndex) ? string.Empty : reader.GetString(physicalIndex)
                });
            }

            return result;
        }

        private static bool DatabaseExists(SqlConnection connection, string database)
        {
            using var command = new SqlCommand("SELECT DB_ID(@name)", connection)
            {
                CommandTimeout = 60
            };
            command.Parameters.Add("@name", SqlDbType.NVarChar, 128).Value = database;
            var result = command.ExecuteScalar();
            return result is not null && result != DBNull.Value;
        }

        private static string EscapeIdentifier(string value) => value.Replace("]", "]]");

        private static string EscapeLiteral(string value) => value.Replace("'", "''");
    }
}

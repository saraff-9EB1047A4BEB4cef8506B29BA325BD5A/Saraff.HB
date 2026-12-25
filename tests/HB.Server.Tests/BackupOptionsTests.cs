using HB.Backup;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace HB.Server.Tests
{
    public sealed class BackupOptionsTests
    {
        private static IConfiguration Config(params (string Key, string? Value)[] values)
        {
            var dictionary = values
                .Where(v => v.Value is not null)
                .ToDictionary(v => v.Key, v => v.Value);
            return new ConfigurationBuilder().AddInMemoryCollection(dictionary!).Build();
        }

        [Fact]
        public void FromConfiguration_Empty_IsNotConfiguredWithDefaults()
        {
            var options = BackupOptions.FromConfiguration(Config());

            Assert.False(options.IsConfigured);
            Assert.Null(options.Directory);
            Assert.Equal(TimeSpan.FromHours(2), options.DailyTime);
            Assert.Equal(14, options.Keep);
            Assert.False(options.IncludeSecrets);
            Assert.False(options.IncludeLogs);
        }

        [Fact]
        public void FromConfiguration_ReadsSettings()
        {
            var options = BackupOptions.FromConfiguration(Config(
                ("Backup:Enabled", "true"),
                ("Backup:Directory", @"D:\Backups\HB"),
                ("Backup:DailyTime", "03:45"),
                ("Backup:Keep", "7"),
                ("Backup:IncludeSecrets", "true"),
                ("Backup:IncludeLogs", "true")));

            Assert.True(options.IsConfigured);
            Assert.Equal(@"D:\Backups\HB", options.Directory);
            Assert.Equal(new TimeSpan(3, 45, 0), options.DailyTime);
            Assert.Equal(7, options.Keep);
            Assert.True(options.IncludeSecrets);
            Assert.True(options.IncludeLogs);
        }

        [Fact]
        public void FromConfiguration_DisabledOrInvalidValues_FallBack()
        {
            Assert.False(BackupOptions.FromConfiguration(Config(("Backup:Enabled", "false"), ("Backup:Directory", @"D:\Backups"))).IsConfigured);

            var options = BackupOptions.FromConfiguration(Config(
                ("Backup:Directory", @"D:\Backups"),
                ("Backup:DailyTime", "99:99"),
                ("Backup:Keep", "0")));
            Assert.Equal(TimeSpan.FromHours(2), options.DailyTime);
            Assert.Equal(14, options.Keep);
        }

        [Fact]
        public void CreateRequest_MapsServerConfiguration()
        {
            var configuration = Config(
                ("SystemConnectionString", "Server=(localdb)\\HomeBuhServer;Database=HB_Primary_System;Integrated Security=true"),
                ("DataDirectory", @"C:\ProgramData\SARAFF\HB 3.0\Data\Service"),
                ("LogDirectory", @"C:\ProgramData\SARAFF\HB 3.0\logs"));
            var options = BackupOptions.FromConfiguration(Config(
                ("Backup:Directory", @"D:\Backups\HB"),
                ("Backup:Keep", "5"),
                ("Backup:IncludeLogs", "true")));

            var request = ServerBackup.CreateRequest(configuration, options);

            Assert.Equal(BackupPaths.ScopeService, request.Scope);
            Assert.Equal("HomeBuhServer", request.Instance);
            Assert.Equal(@"C:\ProgramData\SARAFF\HB 3.0\Data\Service", request.DataDirectory);
            Assert.Equal(@"D:\Backups\HB", request.BackupDirectory);
            Assert.Equal(5, request.Keep);
            Assert.True(request.IncludeLogs);
            Assert.Equal(@"C:\ProgramData\SARAFF\HB 3.0\logs", request.LogsDirectory);
            Assert.Equal(BackupPaths.DefaultTempRoot, request.StagingRoot);
        }

        [Fact]
        public void CreateRequest_DefaultsLogDirectory()
        {
            var configuration = Config(("SystemConnectionString", "Server=(localdb)\\HomeBuhServer;Database=HB_Primary_System;Integrated Security=true"));
            var options = BackupOptions.FromConfiguration(Config(("Backup:Directory", @"D:\Backups\HB")));

            var request = ServerBackup.CreateRequest(configuration, options);

            Assert.Equal(Path.Combine(BackupPaths.DefaultDataRoot, "logs"), request.LogsDirectory);
        }
    }
}

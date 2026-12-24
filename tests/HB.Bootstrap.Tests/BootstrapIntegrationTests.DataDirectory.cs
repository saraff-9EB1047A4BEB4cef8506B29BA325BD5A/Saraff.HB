using HB.Application;
using HB.Bootstrap;
using HB.Contracts;
using Microsoft.Data.SqlClient;
using Xunit;

namespace HB.Bootstrap.Tests
{
    public sealed partial class BootstrapIntegrationTests
    {
        [Fact]
        public async Task Admin_CreateTablespace_UsesConfiguredDataDirectory()
        {
            var directory = Path.Combine(Path.GetTempPath(), "hb-bootstrap-data-" + Guid.NewGuid().ToString("N"));
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var name = "dir" + suffix;
            try
            {
                using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString, directory);
                var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
                var created = await admin.CreateTablespaceAsync(name);
                try
                {
                    Assert.StartsWith("Server=(localdb)\\MSSQLLocalDB;Database=HB_" + name + ";", created.ConnectionString, StringComparison.OrdinalIgnoreCase);
                    Assert.True(File.Exists(Path.Combine(directory, "HB_" + name + ".mdf")));
                    Assert.True(File.Exists(Path.Combine(directory, "HB_" + name + "_log.ldf")));
                }
                finally
                {
                    await admin.DeleteTablespaceAsync(created.Id);
                }
            }
            finally
            {
                SqlConnection.ClearAllPools();
                try
                {
                    if (Directory.Exists(directory))
                    {
                        Directory.Delete(directory, recursive: true);
                    }
                }
                catch
                {
                }
            }
        }

        [Fact]
        public void DataDirectoryProvider_DefaultAndCustom()
        {
            Assert.Equal(HbDataDirectoryProvider.DefaultDirectory, new HbDataDirectoryProvider().GetDataDirectory());
            Assert.Equal(@"C:\custom\data", new HbDataDirectoryProvider(@"C:\custom\data").GetDataDirectory());
        }
    }
}

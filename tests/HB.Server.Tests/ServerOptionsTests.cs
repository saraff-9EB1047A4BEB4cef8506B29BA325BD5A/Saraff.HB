using Microsoft.Extensions.Configuration;
using Xunit;

namespace HB.Server.Tests
{
    public sealed class ServerOptionsTests
    {
        private static IConfiguration Config(params (string Key, string? Value)[] values)
        {
            var dictionary = values
                .Where(v => v.Value is not null)
                .ToDictionary(v => v.Key, v => v.Value);
            return new ConfigurationBuilder().AddInMemoryCollection(dictionary!).Build();
        }

        [Fact]
        public void FromConfiguration_Empty_ReturnsNoListenUrls()
        {
            var options = ServerOptions.FromConfiguration(Config());

            Assert.False(options.HasListenUrls);
            Assert.Null(options.ListenUrls);
        }

        [Fact]
        public void FromConfiguration_ValidSingleAndMultipleUrls()
        {
            var single = ServerOptions.FromConfiguration(Config(("Server:ListenUrls", "http://localhost:5000")));
            Assert.Equal("http://localhost:5000", single.ListenUrls);

            var multiple = ServerOptions.FromConfiguration(Config(("Server:ListenUrls", "http://localhost:5000, http://0.0.0.0:5001")));
            Assert.Equal("http://localhost:5000;http://0.0.0.0:5001", multiple.ListenUrls);
        }

        [Theory]
        [InlineData("localhost:5000")]
        [InlineData("ftp://localhost:5000")]
        [InlineData("http://localhost")]
        [InlineData("http://localhost:0")]
        [InlineData("http://localhost:70000")]
        [InlineData("http://localhost:5000 path")]
        public void FromConfiguration_InvalidUrl_Throws(string value)
        {
            Assert.Throws<InvalidOperationException>(() =>
                ServerOptions.FromConfiguration(Config(("Server:ListenUrls", value))));
        }

        [Theory]
        [InlineData("Server=(localdb)\\HomeBuhServer;Database=HB_Primary_System;Integrated Security=true", "HomeBuhServer")]
        [InlineData("Server=(localdb)\\MSSQLLocalDB;Database=X;Integrated Security=true", "MSSQLLocalDB")]
        [InlineData("Server=.\\SQLEXPRESS;Database=X;Integrated Security=true", null)]
        [InlineData("", null)]
        public void LocalDbWarmup_ExtractsInstanceName(string connectionString, string? expected)
        {
            Assert.Equal(expected, LocalDbWarmup.GetLocalDbInstanceName(connectionString));
        }
    }
}

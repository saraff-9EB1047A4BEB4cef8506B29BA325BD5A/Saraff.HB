using System.Net;
using System.Net.Http;
using System.Text;
using HB.Application;
using HB.Infrastructure.Remote;
using Xunit;

namespace HB.Server.Tests
{
    public sealed class RemoteAdminServiceTests
    {
        [Fact]
        public void AdminQueries_DoNotDeadlock_OnSynchronizationContextBoundThread()
        {
            using var http = new HttpClient(new StubHandler())
            {
                BaseAddress = new Uri("http://localhost")
            };
            var tokens = new HbTokenProvider(http);
            tokens.SetTokens("access", "refresh");
            IHbAdminService admin = new RemoteAdminService(http, tokens);

            Exception? failure = null;
            var thread = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new NonPumpingSynchronizationContext());
                try
                {
                    admin.GetUsersAsync().GetAwaiter().GetResult();
                    admin.GetGroupsAsync().GetAwaiter().GetResult();
                    admin.GetMembershipsAsync().GetAwaiter().GetResult();
                    admin.GetTablespacesAsync().GetAwaiter().GetResult();
                    admin.GetAclAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            })
            {
                IsBackground = true
            };

            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "Remote admin queries deadlocked on the calling synchronization context.");
            Assert.Null(failure);
        }

        private sealed class NonPumpingSynchronizationContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object? state)
            {
            }
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[]", Encoding.UTF8, "application/json")
                });
            }
        }
    }
}

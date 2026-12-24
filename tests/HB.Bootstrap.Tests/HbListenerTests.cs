using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Bootstrap;
using HB.Contracts;
using IoC = Saraff.IoC;
using Xunit;

namespace HB.Bootstrap.Tests
{
    public sealed class HbListenerTests
    {
        [Fact]
        public async Task RoleRestrictedMethod_WithoutRole_FailsWithHbException()
        {
            using var container = CreateContainer(Principal("reader", "reader"));

            var service = (IProxiedAdmin)container.Resolve(typeof(IProxiedAdmin));

            await Assert.ThrowsAsync<HbException>(() => service.GetUsersAsync());
            Assert.Throws<HbException>(() => service.GetVersion());
        }

        [Fact]
        public async Task RoleRestrictedMethod_WithRole_Succeeds()
        {
            using var container = CreateContainer(Principal("admin", "root"));

            var service = (IProxiedAdmin)container.Resolve(typeof(IProxiedAdmin));

            Assert.Equal("ok", await service.GetUsersAsync());
            Assert.Equal("1.0", service.GetVersion());
        }

        [Fact]
        public void TrustedListener_WithoutContext_AllowsRoleRestrictedMethod()
        {
            using var container = CreateContainer(principal: null);

            var service = (IProxiedAdmin)container.Resolve(typeof(IProxiedAdmin));

            Assert.Equal("1.0", service.GetVersion());
        }

        [Fact]
        public void Interceptor_PreservesOriginalExceptionType()
        {
            using var container = CreateContainer(Principal("admin", "root"));

            var service = (IProxiedAdmin)container.Resolve(typeof(IProxiedAdmin));

            var exception = Assert.Throws<HbException>(() => service.Fail());
            Assert.Equal("boom", exception.Message);
        }

        private static IHbPrincipal Principal(string name, params string[] roles)
        {
            return new HbPrincipal(name, roles);
        }

        private static IoC.ServiceContainer CreateContainer(IHbPrincipal? principal)
        {
            var container = new IoC.ServiceContainer();
            container.Bind<IoC.IConfiguration, HbIoCConfiguration>();
            var context = principal is null ? null : new TestSessionContext(principal);
            container.Bind<IHbListener>(context is null ? new HbListener() : new HbListener(context));
            container.Bind<IProxiedAdmin, ProxiedAdmin>();
            return container;
        }

        private sealed class TestSessionContext : Component, IHbSessionContext
        {
            public TestSessionContext(IHbPrincipal principal)
            {
                Principal = principal;
            }

            public IHbPrincipal Principal { get; }

            public string Tablespace => "test";
        }

        public interface IProxiedAdmin
        {
            Task<string> GetUsersAsync();

            string GetVersion();

            string Fail();
        }

        [HbProxyRequired]
        [HbRequiresRole("root")]
        public sealed class ProxiedAdmin : Component, IProxiedAdmin
        {
            public Task<string> GetUsersAsync() => Task.FromResult("ok");

            public string GetVersion() => "1.0";

            public string Fail() => throw new HbException("boom");
        }
    }
}

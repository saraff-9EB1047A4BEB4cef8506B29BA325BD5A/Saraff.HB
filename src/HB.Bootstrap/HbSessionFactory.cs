using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Contracts;
using HB.Infrastructure.Data;
using HB.Infrastructure.Reports;
using HB.Localization;
using IoC = Saraff.IoC;

namespace HB.Bootstrap
{
    public sealed class HbSessionFactory : Component, IHbSessionFactory
    {
        private readonly IoC.ServiceContainer _root;

        public HbSessionFactory(IoC.ServiceContainer root)
        {
            _root = root;
        }

        public IHbSession Open(string userName, string password, string tablespace)
        {
            var principal = Resolve<IAuthenticationService>()
                .AuthenticateAsync(userName, password).GetAwaiter().GetResult();
            return OpenCore(principal, tablespace);
        }

        public IHbSession OpenTrusted(string userName, string tablespace)
        {
            var principal = Resolve<IAuthenticationService>()
                .ResolveAsync(userName).GetAwaiter().GetResult();
            return OpenCore(principal, tablespace);
        }

        public LoginInfo Login(string userName, string password)
        {
            var principal = Resolve<IAuthenticationService>()
                .AuthenticateAsync(userName, password).GetAwaiter().GetResult();
            var available = Resolve<ITablespaceService>()
                .GetAvailableAsync(principal).GetAwaiter().GetResult();
            return new LoginInfo
            {
                UserName = principal.Name,
                SecurityStamp = principal.SecurityStamp,
                Roles = principal.Roles.ToList(),
                Tablespaces = available.Select(t => t.Name).ToList()
            };
        }

        public object GetSystemService(Type serviceType)
        {
            return ((IServiceProvider)_root).GetService(serviceType)
                ?? throw new InvalidOperationException(serviceType.FullName + " is not registered.");
        }

        private IHbSession OpenCore(IHbPrincipal principal, string tablespace)
        {
            var available = Resolve<ITablespaceService>()
                .GetAvailableAsync(principal).GetAwaiter().GetResult();
            var tablespaceInfo = available.FirstOrDefault(t => string.Equals(t.Name, tablespace, StringComparison.OrdinalIgnoreCase))
                ?? throw new HbTablespaceAccessException(HbText.Get(HbKeys.Errors.TablespaceUnavailable));

            var connectionString = string.IsNullOrWhiteSpace(tablespaceInfo.ConnectionString)
                ? @"Server=(localdb)\MSSQLLocalDB;Database=" + tablespaceInfo.Name + ";Integrated Security=true;TrustServerCertificate=true"
                : tablespaceInfo.ConnectionString;

            var nested = _root.CreateNestedContainer();
            var context = new HbSessionContext(principal, tablespaceInfo.Name);
            nested.Bind<IHbSessionContext>(context);
            nested.Bind<IHbListener>(new HbListener(context));
            nested.Bind<IHbDbConnection>(new HbDbConnection(connectionString));
            nested.Bind<IHbAdminService, HbAdminService>();
            nested.Load(typeof(HB.Application.IAccountsService).Assembly);
            nested.Load(typeof(HbDbConnection).Assembly);
            nested.Load(typeof(TransactionsReportProvider).Assembly);

            return new HbSession(nested);
        }

        private T Resolve<T>() where T : class
        {
            return ((IServiceProvider)_root).GetService(typeof(T)) as T
                ?? throw new InvalidOperationException(typeof(T).FullName + " is not registered.");
        }
    }
}

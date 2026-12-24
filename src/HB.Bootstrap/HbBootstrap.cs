using HB.Abstracts;
using HB.Application;
using HB.Contracts;
using HB.Infrastructure.Currency;
using HB.Infrastructure.Data.Repositories;
using IoC = Saraff.IoC;

namespace HB.Bootstrap
{
    public static class HbBootstrap
    {
        public static IHbSessionFactory CreateSessionFactory(string systemConnectionString)
            => CreateSessionFactory(systemConnectionString, dataDirectory: null);

        public static IHbSessionFactory CreateSessionFactory(string systemConnectionString, string? dataDirectory)
        {
            var root = new IoC.ServiceContainer();
            root.Bind<IoC.IConfiguration, HbIoCConfiguration>();
            root.Bind<IHbListener>(new HbListener());
            root.Bind<IHbSystemConnectionStringProvider>(new HbSystemConnectionStringProvider(systemConnectionString));
            root.Bind<IHbDataDirectoryProvider>(new HbDataDirectoryProvider(dataDirectory));
            root.Bind<IPasswordHasher>(new Pbkdf2PasswordHasher());
            root.Bind<ISubjectRepository, SubjectRepository>();
            root.Bind<IGroupMembershipRepository, GroupMembershipRepository>();
            root.Bind<ITablespaceRepository, TablespaceRepository>();
            root.Bind<IAclRepository, AclRepository>();
            root.Bind<IAuthenticationService, AuthenticationService>();
            root.Bind<ITablespaceService, TablespaceService>();
            root.Bind<IHbAdminService, HbAdminService>();
            root.Bind<ICurrencyProviderCatalog>(new CurrencyProviderCatalog());
            root.Bind<ICurrencySettingsService>(new CurrencySettingsService());

            var factory = new HbSessionFactory(root);
            root.Bind<IHbSessionFactory>(factory);
            return factory;
        }
    }
}

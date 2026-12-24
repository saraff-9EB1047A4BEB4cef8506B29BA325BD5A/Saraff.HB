using System;

namespace HB.Contracts
{
    public interface IHbSessionFactory : IDisposable
    {
        IHbSession Open(string userName, string password, string tablespace);

        IHbSession OpenTrusted(string userName, string tablespace);

        LoginInfo Login(string userName, string password);

        object GetSystemService(Type serviceType);
    }
}

using System;

namespace HB.Contracts
{
    public interface IHbSession : IDisposable
    {
        object GetService(Type serviceType);
    }
}

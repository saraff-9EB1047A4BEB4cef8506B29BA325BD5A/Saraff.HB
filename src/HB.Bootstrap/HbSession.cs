using System.ComponentModel;
using HB.Contracts;
using IoC = Saraff.IoC;

namespace HB.Bootstrap
{
    public sealed class HbSession : Component, IHbSession
    {
        private readonly IoC.ServiceContainer _nested;

        public HbSession(IoC.ServiceContainer nested)
        {
            _nested = nested;
        }

        public new object GetService(Type serviceType)
        {
            return ((IServiceProvider)_nested).GetService(serviceType)
                ?? throw new InvalidOperationException("Service " + serviceType.FullName + " is not registered.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _nested.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

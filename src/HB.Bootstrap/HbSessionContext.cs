using System.ComponentModel;
using HB.Contracts;

namespace HB.Bootstrap
{
    public sealed class HbSessionContext : Component, IHbSessionContext
    {
        public HbSessionContext(IHbPrincipal principal, string tablespace)
        {
            Principal = principal;
            Tablespace = tablespace;
        }

        public IHbPrincipal Principal { get; }

        public string Tablespace { get; }
    }
}

using HB.Contracts;
using HB.Domain;

namespace HB.Application
{
    public interface ITablespaceService
    {
        Task<IReadOnlyList<Tablespace>> GetAvailableAsync(IHbPrincipal principal);
    }
}

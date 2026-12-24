using HB.Contracts;

namespace HB.Application
{
    public interface IAuthenticationService
    {
        Task<IHbPrincipal> AuthenticateAsync(string userName, string password);

        Task<IHbPrincipal> ResolveAsync(string userName);

        Task ChangePasswordAsync(string userName, string currentPassword, string newPassword);
    }
}

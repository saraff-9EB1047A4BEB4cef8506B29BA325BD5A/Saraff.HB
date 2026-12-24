namespace HB.Application
{
    public interface IPermissionService
    {
        bool IsAllowed(string role);
    }
}

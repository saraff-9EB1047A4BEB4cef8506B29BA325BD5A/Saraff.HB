namespace HB.Contracts
{
    public interface IHbServiceFactory
    {
        TService GetService<TService>();
    }
}

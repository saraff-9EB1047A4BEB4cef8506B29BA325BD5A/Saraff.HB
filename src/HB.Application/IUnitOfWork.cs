namespace HB.Application
{
    public interface IUnitOfWork
    {
        ITransactionScope Begin();
    }

    public interface ITransactionScope : IDisposable
    {
        void Commit();

        void Rollback();
    }
}

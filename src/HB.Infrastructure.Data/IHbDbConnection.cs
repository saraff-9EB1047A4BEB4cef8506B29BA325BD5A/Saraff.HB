using LinqToDB;
using LinqToDB.Data;

namespace HB.Infrastructure.Data
{
    public interface IHbDbConnection
    {
        DataConnection DataConnection { get; }

        ITable<T> GetTable<T>()
            where T : class;
    }
}

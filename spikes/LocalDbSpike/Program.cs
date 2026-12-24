using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Mapping;
using Microsoft.Data.SqlClient;

const string MasterConn = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";
const string DbName = "HB_Spike";
const string DataDir = @"C:\Users\saraff\AppData\Local\Temp\kilo\hb-spike";
const string MdfPath = DataDir + @"\HB_Spike.mdf";
const string LdfPath = DataDir + @"\HB_Spike_log.ldf";
const string DbConn = "Server=(localdb)\\MSSQLLocalDB;Database=" + DbName + ";Integrated Security=true;TrustServerCertificate=true";

Directory.CreateDirectory(DataDir);

Console.WriteLine("[1] CREATE DATABASE with explicit file paths");
CreateDatabase();
VerifyDatabase();

Console.WriteLine("[2] linq2db provider/version resolution");
var provider = SqlServerTools.GetDataProvider(SqlServerVersion.v2025, SqlServerProvider.MicrosoftDataSqlClient);
Console.WriteLine("Provider name = " + provider.Name);
using (var probe = new DataConnection(new DataOptions().UseConnectionString(provider, DbConn)))
{
    var version = probe.Execute<string>("SELECT @@VERSION");
    Console.WriteLine("SELECT @@VERSION => " + version);
}

Console.WriteLine("[3] linq2db table mapping + CRUD");
using (var db = new DataConnection(new DataOptions().UseConnectionString(provider, DbConn)))
{
    db.CreateTable<Account>();
    var insertedId = db.Insert(new Account { Name = "Основной счёт" });
    Console.WriteLine("Inserted Id = " + insertedId);

    var rows = db.GetTable<Account>().ToList();
    foreach (var row in rows)
    {
        Console.WriteLine($"Row: Id={row.Id}, Name={row.Name}");
    }
}

Console.WriteLine("[4] DROP DATABASE");
DropDatabase();
CleanupFiles();
Console.WriteLine("DONE");

static void CreateDatabase()
{
    using var conn = new SqlConnection(MasterConn);
    conn.Open();
    var sql = "CREATE DATABASE [" + DbName + "] " +
              "ON PRIMARY (NAME = N'" + DbName + "', FILENAME = N'" + MdfPath + "') " +
              "LOG ON (NAME = N'" + DbName + "_log', FILENAME = N'" + LdfPath + "')";
    using var cmd = new SqlCommand(sql, conn);
    cmd.ExecuteNonQuery();
    Console.WriteLine("Created " + DbName);
}

static void VerifyDatabase()
{
    using var conn = new SqlConnection(MasterConn);
    conn.Open();
    using var cmd = new SqlCommand("SELECT DB_ID(N'" + DbName + "')", conn);
    var dbId = cmd.ExecuteScalar();
    Console.WriteLine("DB_ID(" + DbName + ") = " + (dbId is DBNull ? "NULL" : dbId?.ToString() ?? "NULL"));
}

static void DropDatabase()
{
    using var conn = new SqlConnection(MasterConn);
    conn.Open();
    var sql = "IF DB_ID(N'" + DbName + "') IS NOT NULL " +
              "BEGIN ALTER DATABASE [" + DbName + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
              "DROP DATABASE [" + DbName + "]; END";
    using var cmd = new SqlCommand(sql, conn);
    cmd.ExecuteNonQuery();
    Console.WriteLine("Dropped " + DbName);
}

static void CleanupFiles()
{
    foreach (var path in new[] { MdfPath, LdfPath })
    {
        if (File.Exists(path))
        {
            File.Delete(path);
            Console.WriteLine("Removed " + path);
        }
    }
}

[Table("Accounts")]
public sealed class Account
{
    [PrimaryKey, Identity]
    public int Id { get; set; }

    [Column, NotNull]
    public string Name { get; set; } = "";
}

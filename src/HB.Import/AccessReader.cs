using System.Data.OleDb;

namespace HB.Import
{
    public static class AccessReader
    {
        private const string Provider = "Microsoft.ACE.OLEDB.12.0";

        private static OleDbConnection Open(string path)
        {
            var connection = new OleDbConnection("Provider=" + Provider + ";Data Source=" + path + ";Persist Security Info=False;");
            connection.Open();
            return connection;
        }

        public static IReadOnlyList<LegacyUser> ReadUsers(string path)
        {
            var result = new List<LegacyUser>();
            using var connection = Open(path);
            using var command = new OleDbCommand("SELECT USER_ID, NAME, TYPE, PASSW FROM USERS", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var passw = reader.IsDBNull(3) ? null : reader.GetString(3).Trim();
                if (string.IsNullOrWhiteSpace(passw))
                {
                    passw = null;
                }

                result.Add(new LegacyUser(reader.GetInt32(0), GetString(reader, 1), reader.GetInt32(2), passw));
            }

            return result;
        }

        public static IReadOnlyList<LegacyMembership> ReadMemberships(string path)
        {
            var result = new List<LegacyMembership>();
            using var connection = Open(path);
            using var command = new OleDbCommand("SELECT GRANTEE_ID, PRIVILEGE_ID FROM SYSAUTHS", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new LegacyMembership(reader.GetInt32(0), reader.GetInt32(1)));
            }

            return result;
        }

        public static IReadOnlyList<LegacyAccount> ReadAccounts(string path)
        {
            var result = new List<LegacyAccount>();
            using var connection = Open(path);
            using var command = new OleDbCommand("SELECT account_id, name_, describe_, is_group FROM accounts", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new LegacyAccount(reader.GetInt32(0), GetString(reader, 1), GetString(reader, 2), GetBool(reader, 3)));
            }

            return result;
        }

        public static IReadOnlyList<LegacyTransaction> ReadTransactions(string path)
        {
            var result = new List<LegacyTransaction>();
            using var connection = Open(path);
            using var command = new OleDbCommand("SELECT date_, debit, credit, sum_, count_ FROM transactions_log", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new LegacyTransaction(
                    reader.GetDateTime(0),
                    GetString(reader, 1),
                    GetString(reader, 2),
                    GetDecimal(reader, 3),
                    GetDecimal(reader, 4)));
            }

            return result;
        }

        public static IReadOnlyList<LegacyDepositProfit> ReadDepositProfits(string path)
        {
            var result = new List<LegacyDepositProfit>();
            using var connection = Open(path);
            using var command = new OleDbCommand("SELECT date_, deposit_id, currency_id, sum_ FROM profits_of_deposits", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new LegacyDepositProfit(
                    reader.GetDateTime(0),
                    GetString(reader, 1),
                    GetString(reader, 2),
                    GetDecimal(reader, 3)));
            }

            return result;
        }

        private static string GetString(OleDbDataReader reader, int ordinal)
        {
            return reader.GetString(ordinal).Trim();
        }

        private static bool GetBool(OleDbDataReader reader, int ordinal)
        {
            return Convert.ToBoolean(reader.GetValue(ordinal));
        }

        private static decimal GetDecimal(OleDbDataReader reader, int ordinal)
        {
            return (decimal)reader.GetDouble(ordinal);
        }
    }
}

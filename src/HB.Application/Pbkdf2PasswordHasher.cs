using System.ComponentModel;
using System.Security.Cryptography;

namespace HB.Application
{
    public sealed class Pbkdf2PasswordHasher : Component, IPasswordHasher
    {
        private const int Iterations = 100000;
        private const int SaltSize = 16;
        private const int HashSize = 32;
        private static readonly HashAlgorithmName Algorithm = HashAlgorithmName.SHA256;

        public string Hash(string password)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
            byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, Algorithm, HashSize);
            return string.Join('$', new[]
            {
                "PBKDF2",
                Algorithm.Name,
                Iterations.ToString(),
                Convert.ToBase64String(salt),
                Convert.ToBase64String(hash)
            });
        }

        public bool Verify(string password, string hashRecord)
        {
            string[] parts = hashRecord.Split('$');
            if (parts.Length != 5 || parts[0] != "PBKDF2")
            {
                return false;
            }

            var algorithm = new HashAlgorithmName(parts[1]);
            int iterations = int.Parse(parts[2]);
            byte[] salt = Convert.FromBase64String(parts[3]);
            byte[] expected = Convert.FromBase64String(parts[4]);

            byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, algorithm, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
    }
}

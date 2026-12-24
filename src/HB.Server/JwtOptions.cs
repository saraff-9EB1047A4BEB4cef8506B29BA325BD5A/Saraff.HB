using System.Globalization;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace HB.Server
{
    public sealed class JwtOptions
    {
        public JwtOptions(string key, TimeSpan accessTokenLifetime, TimeSpan refreshTokenLifetime, TimeSpan clockSkew)
        {
            Key = key;
            AccessTokenLifetime = accessTokenLifetime;
            RefreshTokenLifetime = refreshTokenLifetime;
            ClockSkew = clockSkew;
        }

        public string Key { get; }

        public TimeSpan AccessTokenLifetime { get; }

        public TimeSpan RefreshTokenLifetime { get; }

        public TimeSpan ClockSkew { get; }

        public SymmetricSecurityKey SigningKey => new(Encoding.UTF8.GetBytes(Key));

        public TokenValidationParameters CreateValidationParameters() => new()
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = SigningKey,
            ValidateLifetime = true,
            ClockSkew = ClockSkew
        };

        public static JwtOptions FromConfiguration(IConfiguration configuration)
        {
            var key = configuration["Jwt:Key"];
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new InvalidOperationException(
                    "Не настроен ключ подписи JWT (Jwt:Key). Укажите его через переменную окружения Jwt__Key или user-secrets.");
            }

            if (Encoding.UTF8.GetByteCount(key) < 32)
            {
                throw new InvalidOperationException(
                    "Ключ подписи JWT (Jwt:Key) должен содержать не менее 32 байт.");
            }

            var access = ReadLifetime(configuration, "Jwt:AccessTokenLifetime", TimeSpan.FromMinutes(15));
            var refresh = ReadLifetime(configuration, "Jwt:RefreshTokenLifetime", TimeSpan.FromDays(7));
            var skew = ReadLifetime(configuration, "Jwt:ClockSkew", TimeSpan.FromSeconds(30), allowZero: true);

            if (refresh <= access)
            {
                throw new InvalidOperationException(
                    "Время жизни refresh-токена (Jwt:RefreshTokenLifetime) должно быть больше времени жизни access-токена (Jwt:AccessTokenLifetime).");
            }

            return new JwtOptions(key, access, refresh, skew);
        }

        private static TimeSpan ReadLifetime(IConfiguration configuration, string key, TimeSpan fallback, bool allowZero = false)
        {
            var raw = configuration[key];
            if (string.IsNullOrWhiteSpace(raw))
            {
                return fallback;
            }

            if (!TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out var value)
                || value < TimeSpan.Zero
                || (!allowZero && value == TimeSpan.Zero))
            {
                throw new InvalidOperationException($"Некорректное значение {key}: «{raw}». Ожидается TimeSpan, например 00:15:00.");
            }

            return value;
        }
    }
}

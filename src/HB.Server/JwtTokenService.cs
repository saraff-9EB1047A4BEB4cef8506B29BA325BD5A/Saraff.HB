using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace HB.Server
{
    public sealed class JwtTokenPair
    {
        public JwtTokenPair(string accessToken, string refreshToken)
        {
            AccessToken = accessToken;
            RefreshToken = refreshToken;
        }

        public string AccessToken { get; }

        public string RefreshToken { get; }
    }

    public static class JwtTokenService
    {
        public const string SubClaim = "sub";
        public const string RoleClaim = "role";
        public const string SecurityStampClaim = "stamp";
        public const string TokenTypeClaim = "token_type";
        public const string AccessTokenType = "access";
        public const string RefreshTokenType = "refresh";

        private static readonly JwtSecurityTokenHandler Handler = new() { MapInboundClaims = false };

        public static JwtTokenPair CreatePair(string userName, IEnumerable<string> roles, string securityStamp, JwtOptions options)
        {
            return new JwtTokenPair(
                CreateAccessToken(userName, roles, securityStamp, options),
                CreateRefreshToken(userName, securityStamp, options));
        }

        public static string CreateAccessToken(string userName, IEnumerable<string> roles, string securityStamp, JwtOptions options)
        {
            var claims = new List<Claim>
            {
                new(SubClaim, userName),
                new(TokenTypeClaim, AccessTokenType),
                new(SecurityStampClaim, securityStamp)
            };

            foreach (var role in roles)
            {
                claims.Add(new Claim(RoleClaim, role));
            }

            return Write(claims, options.AccessTokenLifetime, options);
        }

        public static string CreateRefreshToken(string userName, string securityStamp, JwtOptions options)
        {
            var claims = new List<Claim>
            {
                new(SubClaim, userName),
                new(TokenTypeClaim, RefreshTokenType),
                new(SecurityStampClaim, securityStamp)
            };

            return Write(claims, options.RefreshTokenLifetime, options);
        }

        public static ClaimsPrincipal? ValidateRefreshToken(string? refreshToken, JwtOptions options)
        {
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return null;
            }

            try
            {
                var principal = Handler.ValidateToken(refreshToken, options.CreateValidationParameters(), out _);
                var tokenType = principal.FindFirst(TokenTypeClaim)?.Value;
                return string.Equals(tokenType, RefreshTokenType, StringComparison.Ordinal) ? principal : null;
            }
            catch (Exception ex) when (ex is SecurityTokenException || ex is ArgumentException)
            {
                return null;
            }
        }

        public static bool StampsEqual(string? first, string? second)
        {
            var a = Encoding.UTF8.GetBytes(first ?? string.Empty);
            var b = Encoding.UTF8.GetBytes(second ?? string.Empty);
            return a.Length > 0 && a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }

        private static string Write(IEnumerable<Claim> claims, TimeSpan lifetime, JwtOptions options)
        {
            var now = DateTime.UtcNow;
            var token = new JwtSecurityToken(
                claims: claims,
                notBefore: now,
                expires: now.Add(lifetime),
                signingCredentials: new SigningCredentials(options.SigningKey, SecurityAlgorithms.HmacSha256));
            return Handler.WriteToken(token);
        }
    }

    public sealed class LoginRequest
    {
        public string User { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}

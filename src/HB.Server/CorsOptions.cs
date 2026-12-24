using Microsoft.Extensions.Configuration;

namespace HB.Server
{
    public sealed class CorsOptions
    {
        public const string PolicyName = "hb-web";

        private CorsOptions(string[] allowedOrigins, bool allowAnyOrigin)
        {
            AllowedOrigins = allowedOrigins;
            AllowAnyOrigin = allowAnyOrigin;
        }

        public IReadOnlyList<string> AllowedOrigins { get; }

        public bool AllowAnyOrigin { get; }

        public bool IsEnabled => AllowAnyOrigin || AllowedOrigins.Count > 0;

        public static CorsOptions FromConfiguration(IConfiguration configuration)
        {
            var configured = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                ?? Array.Empty<string>();
            var origins = new List<string>();
            foreach (var raw in configured)
            {
                var value = (raw ?? string.Empty).Trim();
                if (value.Length == 0)
                {
                    continue;
                }

                if (value.Contains('*')
                    || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
                    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                    || !string.IsNullOrEmpty(uri.Query)
                    || !string.IsNullOrEmpty(uri.Fragment)
                    || uri.AbsolutePath != "/")
                {
                    throw new InvalidOperationException(
                        $"Некорректный origin в Cors:AllowedOrigins: «{raw}». Ожидается точный origin вида https://example.com (без пути, query и «*»).");
                }

                var normalized = $"{uri.Scheme}://{uri.Authority}";
                if (!origins.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                {
                    origins.Add(normalized);
                }
            }

            var allowAnyOrigin = configuration.GetValue<bool>("Cors:AllowAnyOrigin");
            return new CorsOptions(origins.ToArray(), allowAnyOrigin);
        }
    }
}

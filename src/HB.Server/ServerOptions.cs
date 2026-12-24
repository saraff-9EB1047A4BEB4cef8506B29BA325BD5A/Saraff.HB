using Microsoft.Extensions.Configuration;

namespace HB.Server
{
    public sealed class ServerOptions
    {
        private ServerOptions(string? listenUrls)
        {
            ListenUrls = listenUrls;
        }

        public string? ListenUrls { get; }

        public bool HasListenUrls => !string.IsNullOrWhiteSpace(ListenUrls);

        public static ServerOptions FromConfiguration(IConfiguration configuration)
        {
            var raw = configuration["Server:ListenUrls"];
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new ServerOptions(null);
            }

            var urls = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (urls.Length == 0)
            {
                throw new InvalidOperationException("Некорректное значение Server:ListenUrls: список адресов пуст.");
            }

            foreach (var url in urls)
            {
                if (url.Contains('\r') || url.Contains('\n') || url.Contains(' '))
                {
                    throw new InvalidOperationException($"Некорректное значение Server:ListenUrls: «{raw}».");
                }

                if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Некорректное значение Server:ListenUrls: «{url}». Ожидается http:// или https://.");
                }

                var hostPart = url[(url.IndexOf("://", StringComparison.Ordinal) + 3)..];
                var slash = hostPart.IndexOf('/');
                if (slash >= 0)
                {
                    hostPart = hostPart[..slash];
                }

                var colon = hostPart.LastIndexOf(':');
                if (colon <= 0 || colon == hostPart.Length - 1
                    || !int.TryParse(hostPart[(colon + 1)..], out var port)
                    || port is < 1 or > 65535)
                {
                    throw new InvalidOperationException($"Некорректное значение Server:ListenUrls: «{url}». Ожидается адрес с портом, например http://localhost:5000.");
                }
            }

            return new ServerOptions(string.Join(";", urls));
        }
    }
}

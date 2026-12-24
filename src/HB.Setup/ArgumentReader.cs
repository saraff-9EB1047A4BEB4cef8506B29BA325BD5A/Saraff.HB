using System.Globalization;

namespace HB.Setup
{
    public sealed class ArgumentReader
    {
        private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

        public ArgumentReader(string[] args, int startIndex = 0)
        {
            for (int i = startIndex; i < args.Length; i++)
            {
                var arg = args[i];
                if (!arg.StartsWith("--", StringComparison.Ordinal))
                {
                    continue;
                }

                var name = arg[2..];
                string? value = null;
                var equals = name.IndexOf('=');
                if (equals >= 0)
                {
                    value = name[(equals + 1)..];
                    name = name[..equals];
                }
                else if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    value = args[++i];
                }

                _values[name] = value;
            }
        }

        public string? Get(string name)
            => _values.TryGetValue(name, out var value) ? value : null;

        public string Get(string name, string fallback)
            => string.IsNullOrWhiteSpace(Get(name)) ? fallback : Get(name)!;

        public bool Has(string name) => _values.ContainsKey(name);

        public int GetInt(string name, int fallback)
        {
            var raw = Get(name);
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;
        }

        public int GetIntStrict(string name, int fallback)
        {
            var raw = Get(name);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return fallback;
            }

            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                throw new InvalidOperationException($"Параметр --{name} должен быть целым числом.");
            }

            return value;
        }
    }
}

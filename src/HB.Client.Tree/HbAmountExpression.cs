using System.Globalization;

namespace HB.Client.Tree
{
    internal static class HbAmountExpression
    {
        private const int MaxLength = 256;
        private const int MaxDepth = 32;
        private const NumberStyles AmountNumberStyles = NumberStyles.AllowDecimalPoint;

        internal static bool TryEvaluate(string? text, out decimal value, out bool hasOperation)
        {
            value = 0m;
            hasOperation = false;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            var source = text.Trim();
            if (source.Length > MaxLength)
            {
                return false;
            }

            var parser = new Parser(source);
            try
            {
                if (!parser.TryParseExpression(0, out value))
                {
                    value = 0m;
                    return false;
                }

                parser.SkipWhitespace();
                if (!parser.AtEnd)
                {
                    value = 0m;
                    return false;
                }

                hasOperation = parser.HasOperation;
                return true;
            }
            catch (OverflowException)
            {
                value = 0m;
                return false;
            }
            catch (DivideByZeroException)
            {
                value = 0m;
                return false;
            }
        }

        private sealed class Parser
        {
            private readonly string _source;
            private int _pos;

            public Parser(string source)
            {
                _source = source;
            }

            public bool HasOperation { get; private set; }

            public bool AtEnd => _pos >= _source.Length;

            public void SkipWhitespace()
            {
                while (_pos < _source.Length && char.IsWhiteSpace(_source[_pos]))
                {
                    _pos++;
                }
            }

            public bool TryParseExpression(int depth, out decimal value)
            {
                value = 0m;
                if (depth > MaxDepth)
                {
                    return false;
                }

                if (!TryParseTerm(depth, out value))
                {
                    return false;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _source.Length)
                    {
                        return true;
                    }

                    var op = _source[_pos];
                    if (op != '+' && op != '-')
                    {
                        return true;
                    }

                    _pos++;
                    HasOperation = true;
                    if (!TryParseTerm(depth, out var right))
                    {
                        value = 0m;
                        return false;
                    }

                    value = op == '+' ? checked(value + right) : checked(value - right);
                }
            }

            private bool TryParseTerm(int depth, out decimal value)
            {
                value = 0m;
                if (!TryParseFactor(depth, out value))
                {
                    return false;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _source.Length)
                    {
                        return true;
                    }

                    var op = _source[_pos];
                    if (op != '*' && op != '/')
                    {
                        return true;
                    }

                    _pos++;
                    HasOperation = true;
                    if (!TryParseFactor(depth, out var right))
                    {
                        value = 0m;
                        return false;
                    }

                    if (op == '*')
                    {
                        value = checked(value * right);
                    }
                    else
                    {
                        if (right == 0m)
                        {
                            value = 0m;
                            return false;
                        }

                        value /= right;
                    }
                }
            }

            private bool TryParseFactor(int depth, out decimal value)
            {
                value = 0m;
                if (depth > MaxDepth)
                {
                    return false;
                }

                SkipWhitespace();
                if (_pos >= _source.Length)
                {
                    return false;
                }

                var c = _source[_pos];
                if (c == '+' || c == '-')
                {
                    _pos++;
                    HasOperation = true;
                    if (!TryParseFactor(depth + 1, out var inner))
                    {
                        return false;
                    }

                    value = c == '-' ? -inner : inner;
                    return true;
                }

                if (c == '(')
                {
                    _pos++;
                    HasOperation = true;
                    if (!TryParseExpression(depth + 1, out value))
                    {
                        return false;
                    }

                    SkipWhitespace();
                    if (_pos >= _source.Length || _source[_pos] != ')')
                    {
                        value = 0m;
                        return false;
                    }

                    _pos++;
                    return true;
                }

                return TryParseNumber(out value);
            }

            private bool TryParseNumber(out decimal value)
            {
                value = 0m;
                SkipWhitespace();
                var start = _pos;
                if (_pos < _source.Length && IsDigit(_source[_pos]))
                {
                    while (_pos < _source.Length && IsDigit(_source[_pos]))
                    {
                        _pos++;
                    }
                }

                if (_pos < _source.Length && (_source[_pos] == '.' || _source[_pos] == ',')
                    && _pos + 1 < _source.Length && IsDigit(_source[_pos + 1]))
                {
                    _pos++;
                    while (_pos < _source.Length && IsDigit(_source[_pos]))
                    {
                        _pos++;
                    }
                }

                if (_pos == start)
                {
                    return false;
                }

                var token = _source[start.._pos];
                if (decimal.TryParse(token, AmountNumberStyles, CultureInfo.CurrentCulture, out value))
                {
                    return true;
                }

                return decimal.TryParse(token.Replace(',', '.'), AmountNumberStyles, CultureInfo.InvariantCulture, out value);
            }

            private static bool IsDigit(char c) => c >= '0' && c <= '9';
        }
    }
}

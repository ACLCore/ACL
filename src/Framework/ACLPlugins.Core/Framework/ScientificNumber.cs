using System;
using System.Globalization;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 科学计数法解析与规格上下限格式化（支持 <c>1.5e-5</c>、<c>1.5*10^-5</c>、<c>10^4</c>、<c>1×10⁴</c>）。
    /// </summary>
    public static class ScientificNumber
    {
        private static readonly char[] SuperscriptDigits = ['⁰', '¹', '²', '³', '⁴', '⁵', '⁶', '⁷', '⁸', '⁹'];

        /// <summary>
        /// 解析普通数值或科学计数字符串（如 <c>20</c>、<c>1.5e-5</c>、<c>1.5*10^-5</c>、<c>10^4</c>、<c>1×10⁴</c>）。
        /// </summary>
        public static bool TryParse(string? input, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(input)) return false;

            var normalized = NormalizeSuperscripts(input.Trim())
                .Replace(" ", "")
                .ToLowerInvariant()
                .Replace("－", "-").Replace("—", "-").Replace("–", "-").Replace("⁻", "-")
                .Replace("＋", "+").Replace("⁺", "+")
                .Replace("＊", "*").Replace("×", "*").Replace("x10^", "*10^")
                .Replace("＾", "^");

            if (decimal.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return true;

            bool negative = false;
            if (normalized.StartsWith('-'))
            {
                negative = true;
                normalized = normalized[1..];
            }
            else if (normalized.StartsWith('+'))
            {
                normalized = normalized[1..];
            }

            try
            {
                decimal? computed = null;
                if (normalized.Contains("*10^", StringComparison.Ordinal))
                {
                    var parts = normalized.Split("*10^", StringSplitOptions.None);
                    if (parts.Length == 2
                        && decimal.TryParse($"{parts[0]}e{parts[1]}", NumberStyles.Float, CultureInfo.InvariantCulture, out var exactSci))
                    {
                        computed = exactSci;
                    }
                    else if (parts.Length == 2
                        && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var coeff)
                        && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var exp))
                    {
                        computed = (decimal)(coeff * Math.Pow(10, exp));
                    }
                }
                else if (normalized.Contains('^', StringComparison.Ordinal))
                {
                    var parts = normalized.Split('^');
                    if (parts.Length == 2
                        && parts[0] == "10"
                        && decimal.TryParse($"1e{parts[1]}", NumberStyles.Float, CultureInfo.InvariantCulture, out var exactPow10))
                    {
                        computed = exactPow10;
                    }
                    else if (parts.Length == 2
                        && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var baseNum)
                        && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var exp))
                    {
                        computed = (decimal)Math.Pow(baseNum, exp);
                    }
                }

                if (computed.HasValue)
                {
                    value = negative ? -computed.Value : computed.Value;
                    return true;
                }
            }
            catch (OverflowException)
            {
                return false;
            }

            return false;
        }

        /// <summary>
        /// 格式化为易于阅读的数值或带上标的科学计数（如 <c>20</c>、<c>1×10⁴</c>、<c>1.5×10⁻⁵</c>）。
        /// </summary>
        public static string FormatSuperscript(decimal? val)
        {
            if (!val.HasValue) return string.Empty;
            var v = val.Value;
            if (v == 0m) return "0";

            var abs = Math.Abs((double)v);
            if (abs >= 0.0001 && abs < 10000)
                return v.ToString("0.######", CultureInfo.InvariantCulture);

            var exp = (int)Math.Floor(Math.Log10(abs));
            var mantissa = (decimal)(abs / Math.Pow(10, exp));
            mantissa = Math.Round(mantissa, 6);
            if (mantissa >= 10m)
            {
                mantissa /= 10m;
                exp++;
            }

            var sign = v < 0 ? "-" : "";
            var mantissaText = mantissa.ToString("0.######", CultureInfo.InvariantCulture);
            return $"{sign}{mantissaText}×10{ToSuperscript(exp)}";
        }

        /// <summary>
        /// 格式化为可编辑的幂次串（如 <c>20</c>、<c>10^4</c>、<c>1.5*10^-5</c>）。
        /// </summary>
        public static string FormatPowerString(decimal? val)
        {
            if (!val.HasValue) return string.Empty;
            var v = val.Value;
            if (v == 0m) return "0";

            var abs = Math.Abs((double)v);
            var log = Math.Log10(abs);
            if (Math.Abs(log - Math.Round(log)) < 1e-7 && (abs >= 10000 || abs < 0.0001))
                return (v < 0 ? "-10^" : "10^") + Math.Round(log).ToString(CultureInfo.InvariantCulture);

            if (abs >= 0.0001 && abs < 10000)
                return v.ToString("0.######", CultureInfo.InvariantCulture);

            var sci = v.ToString("0.#####E+0", CultureInfo.InvariantCulture)
                .Replace("E+", "*10^", StringComparison.Ordinal)
                .Replace("E-", "*10^-", StringComparison.Ordinal);
            if (sci.StartsWith("1*10^", StringComparison.Ordinal)) sci = sci["1*".Length..];
            if (sci.StartsWith("-1*10^", StringComparison.Ordinal)) sci = "-" + sci["-1*".Length..];
            if (sci.EndsWith("*10^0", StringComparison.Ordinal)) return sci[..^"*10^0".Length];
            return sci;
        }

        /// <summary>
        /// 组合比较符号与规格限值（如 <c>≥ 1×10⁴</c>、<c>≤ 1×10⁹</c>、<c>≥ 20</c>）。
        /// </summary>
        public static string FormatSpecLimit(string? symbol, decimal? val)
        {
            if (!val.HasValue) return string.Empty;
            var formatted = FormatSuperscript(val);
            return string.IsNullOrWhiteSpace(symbol) ? formatted : $"{symbol} {formatted}";
        }

        private static string ToSuperscript(int number)
        {
            var text = number.ToString(CultureInfo.InvariantCulture);
            Span<char> buffer = stackalloc char[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                var c = text[i];
                buffer[i] = c == '-' ? '⁻' : (c is >= '0' and <= '9' ? SuperscriptDigits[c - '0'] : c);
            }
            return new string(buffer);
        }

        private static string NormalizeSuperscripts(string input)
        {
            if (input.IndexOfAny(['⁰', '¹', '²', '³', '⁴', '⁵', '⁶', '⁷', '⁸', '⁹', '⁻', '⁺']) < 0)
                return input;

            var sb = new System.Text.StringBuilder(input.Length + 4);
            bool inSuper = false;
            foreach (var ch in input)
            {
                int digit = Array.IndexOf(SuperscriptDigits, ch);
                if (digit >= 0 || ch is '⁻' or '⁺')
                {
                    if (!inSuper)
                    {
                        if (sb.Length > 0 && sb[^1] != '^') sb.Append('^');
                        inSuper = true;
                    }
                    sb.Append(digit >= 0 ? (char)('0' + digit) : (ch == '⁻' ? '-' : '+'));
                }
                else
                {
                    inSuper = false;
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }
}

using System;

namespace ACLPlugins.Data.Operations.Services.Operators
{
    /// <summary>
    /// 字符串到强类型的安全值转换工具。
    /// 内置常用 CLR 类型转换，失败时返回 null（不抛异常）。
    /// </summary>
    public static class FilterValueConverter
    {
        public static object? Convert(string? rawValue, Type targetType)
        {
            if (string.IsNullOrEmpty(rawValue) || targetType is null) return null;

            var cleaned = Unquote(rawValue.Trim());
            var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;

            try
            {
                if (underlyingType == typeof(string)) return cleaned;
                if (underlyingType == typeof(int)) return int.Parse(cleaned);
                if (underlyingType == typeof(long)) return long.Parse(cleaned);
                if (underlyingType == typeof(short)) return short.Parse(cleaned);
                if (underlyingType == typeof(byte)) return byte.Parse(cleaned);
                if (underlyingType == typeof(decimal)) return decimal.Parse(cleaned);
                if (underlyingType == typeof(double)) return double.Parse(cleaned);
                if (underlyingType == typeof(float)) return float.Parse(cleaned);
                if (underlyingType == typeof(bool)) return bool.Parse(cleaned);
                if (underlyingType == typeof(Guid)) return Guid.Parse(cleaned);
                if (underlyingType == typeof(DateTime)) return DateTime.Parse(cleaned);
                if (underlyingType.IsEnum) return Enum.Parse(underlyingType, cleaned, ignoreCase: true);

                return System.Convert.ChangeType(cleaned, underlyingType);
            }
            catch
            {
                return null;
            }
        }

        public static string Unquote(string str)
        {
            if (string.IsNullOrEmpty(str)) return str;
            var trimmed = str.Trim();
            if ((trimmed.StartsWith("'") && trimmed.EndsWith("'")) || (trimmed.StartsWith("\"") && trimmed.EndsWith("\"")))
            {
                if (trimmed.Length < 2) return string.Empty;
                var q = trimmed[0].ToString();
                // 引号内用两个引号表示一个引号（OData 写法）：'O''Brien' 即 O'Brien
                return trimmed.Substring(1, trimmed.Length - 2).Replace(q + q, q);
            }
            return trimmed;
        }
    }
}

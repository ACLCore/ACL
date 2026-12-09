using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ACLPlugins.Data.Services
{
    /// <summary>
    /// 宽松的 DateTime 转换器：兼容字符串、Unix 毫秒时间戳与 null 输入，输出统一为 "yyyy-MM-dd HH:mm:ss"。
    /// </summary>
    public class FlexibleDateTimeConverter : JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return default;
            if (reader.TokenType == JsonTokenType.String)
            {
                var str = reader.GetString();
                if (string.IsNullOrWhiteSpace(str)) return default;
                if (DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
                    return dt.Kind == DateTimeKind.Local ? dt.ToUniversalTime() : dt;
            }
            if (reader.TokenType == JsonTokenType.Number)
            {
                return DateTime.UnixEpoch.AddMilliseconds(reader.GetInt64());
            }
            return default;
        }

        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.ToString("yyyy-MM-dd HH:mm:ss"));
        }
    }

    /// <summary>
    /// 宽松的可空 DateTime 转换器：兼容字符串、null 输入，输出统一为 "yyyy-MM-dd HH:mm:ss"。
    /// </summary>
    public class FlexibleNullableDateTimeConverter : JsonConverter<DateTime?>
    {
        public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return null;
            if (reader.TokenType == JsonTokenType.String)
            {
                var str = reader.GetString();
                if (string.IsNullOrWhiteSpace(str)) return null;
                if (DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
                    return dt.Kind == DateTimeKind.Local ? dt.ToUniversalTime() : dt;
            }
            return null;
        }

        public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
        {
            if (value.HasValue)
                writer.WriteStringValue(value.Value.ToString("yyyy-MM-dd HH:mm:ss"));
            else
                writer.WriteNullValue();
        }
    }

    /// <summary>
    /// 宽松的 String 转换器：当 JSON 传入数字 (Number)、布尔值 (Boolean) 或对象时，自动转换为字符串，
    /// 彻底防止 System.Text.Json 抛出 "Cannot get the value of a token type 'Number' as a string" 错误。
    /// </summary>
    public class FlexibleStringConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return null;
            if (reader.TokenType == JsonTokenType.String) return reader.GetString();
            if (reader.TokenType == JsonTokenType.Number)
            {
                if (reader.TryGetInt64(out long l)) return l.ToString();
                if (reader.TryGetDouble(out double d)) return d.ToString(System.Globalization.CultureInfo.InvariantCulture);
                using var numDoc = JsonDocument.ParseValue(ref reader);
                return numDoc.RootElement.GetRawText();
            }
            if (reader.TokenType == JsonTokenType.True) return "true";
            if (reader.TokenType == JsonTokenType.False) return "false";

            using var doc = JsonDocument.ParseValue(ref reader);
            return doc.RootElement.GetRawText();
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value);
        }
    }
}

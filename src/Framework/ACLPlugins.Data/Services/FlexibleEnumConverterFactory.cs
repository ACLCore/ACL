using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ACLPlugins.Data.Services
{
    /// <summary>
    /// 枚举转换器：名称、数字、数字字符串都能读。
    /// 未选择时前端会提交 null 或 ""。可空枚举变成 null；非空枚举变成 default（通常是 0）。
    /// 非空枚举必须 HandleNull=true，否则 System.Text.Json 在调用 Read 之前就拒绝 null。
    /// </summary>
    public class FlexibleEnumConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert)
        {
            return typeToConvert.IsEnum || (Nullable.GetUnderlyingType(typeToConvert)?.IsEnum == true);
        }

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            var isNullable = Nullable.GetUnderlyingType(typeToConvert) != null;
            var enumType = Nullable.GetUnderlyingType(typeToConvert) ?? typeToConvert;

            var converterType = isNullable
                ? typeof(NullableEnumConverter<>).MakeGenericType(enumType)
                : typeof(NonNullableEnumConverter<>).MakeGenericType(enumType);

            return (JsonConverter)Activator.CreateInstance(converterType)!;
        }

        private class NullableEnumConverter<T> : JsonConverter<T?> where T : struct, Enum
        {
            public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType == JsonTokenType.Null) return null;
                if (reader.TokenType == JsonTokenType.String)
                {
                    var str = reader.GetString();
                    if (string.IsNullOrWhiteSpace(str)) return null;
                    if (Enum.TryParse<T>(str, ignoreCase: true, out var result)) return result;
                    if (int.TryParse(str, out var intVal)) return (T)(object)intVal;
                }
                else if (reader.TokenType == JsonTokenType.Number)
                {
                    var intVal = reader.GetInt32();
                    return (T)(object)intVal;
                }
                return null;
            }

            public override void Write(Utf8JsonWriter writer, T? value, JsonSerializerOptions options)
            {
                if (!value.HasValue)
                {
                    writer.WriteNullValue();
                }
                else
                {
                    writer.WriteStringValue(value.Value.ToString());
                }
            }
        }

        private class NonNullableEnumConverter<T> : JsonConverter<T> where T : struct, Enum
        {
            public override bool HandleNull => true;

            public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType == JsonTokenType.Null) return default;
                if (reader.TokenType == JsonTokenType.String)
                {
                    var str = reader.GetString();
                    if (string.IsNullOrWhiteSpace(str)) return default;
                    if (Enum.TryParse<T>(str, ignoreCase: true, out var result)) return result;
                    if (int.TryParse(str, out var intVal)) return (T)(object)intVal;
                }
                else if (reader.TokenType == JsonTokenType.Number)
                {
                    var intVal = reader.GetInt32();
                    return (T)(object)intVal;
                }
                return default;
            }

            public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
            {
                writer.WriteStringValue(value.ToString());
            }
        }
    }
}

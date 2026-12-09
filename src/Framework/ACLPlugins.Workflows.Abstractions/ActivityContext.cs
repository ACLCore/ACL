using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 某个活动在流程中的实例化配置与上下文
/// </summary>
public sealed class ActivityContext
{
    private static readonly JsonSerializerOptions PropertySerializerOptions = CreatePropertySerializerOptions();

    public string ActivityId { get; }
    public IActivity Activity { get; }
    public JsonObject Properties { get; }

    public ActivityContext(string activityId, IActivity activity, JsonObject? properties = null)
    {
        ActivityId = activityId;
        Activity = activity;
        Properties = properties ?? new JsonObject();
    }

    /// <summary>
    /// 读取活动设计期配置的属性值。属性名忽略大小写；数字/布尔兼容 JSON 字符串。
    /// </summary>
    public T? GetProperty<T>(string propertyName)
    {
        var node = FindProperty(Properties, propertyName);
        if (node == null)
        {
            return default;
        }

        try
        {
            if (typeof(T) == typeof(string))
            {
                return (T)(object)ReadString(node);
            }

            return node.Deserialize<T>(PropertySerializerOptions);
        }
        catch (JsonException)
        {
            return CoerceFromString<T>(node.ToString());
        }
    }

    /// <summary>
    /// 在活动属性袋中按忽略大小写查找节点。
    /// </summary>
    public static JsonNode? FindProperty(JsonObject? properties, string? propertyName)
    {
        if (properties == null || string.IsNullOrWhiteSpace(propertyName))
        {
            return null;
        }

        if (properties.TryGetPropertyValue(propertyName, out var exact) && exact != null)
        {
            return exact;
        }

        foreach (var kv in properties)
        {
            if (string.Equals(kv.Key, propertyName, StringComparison.OrdinalIgnoreCase) && kv.Value != null)
            {
                return kv.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// 必填属性是否缺失或空白。布尔 false、数字 0 视为已填写。
    /// </summary>
    public static bool IsPropertyMissingOrEmpty(JsonObject? properties, string propertyName)
    {
        var node = FindProperty(properties, propertyName);
        if (node == null)
        {
            return true;
        }

        if (node is JsonValue value)
        {
            if (value.TryGetValue<string>(out var text))
            {
                return string.IsNullOrWhiteSpace(text);
            }

            return false;
        }

        var json = node.ToJsonString();
        return string.IsNullOrWhiteSpace(json) || json == "{}" || json == "[]" || json == "null";
    }

    private static JsonSerializerOptions CreatePropertySerializerOptions()
    {
        var options = new JsonSerializerOptions
        {
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new FlexibleBooleanConverter());
        options.Converters.Add(new FlexibleNullableBooleanConverter());
        return options;
    }

    private static string ReadString(JsonNode node)
    {
        if (node is JsonValue value)
        {
            if (value.TryGetValue<string>(out var text))
            {
                return text;
            }

            return value.ToString();
        }

        return node.ToJsonString();
    }

    private static T? CoerceFromString<T>(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return default;
        }

        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        try
        {
            if (target == typeof(bool))
            {
                if (bool.TryParse(raw, out var b)) return (T)(object)b;
                if (raw == "1") return (T)(object)true;
                if (raw == "0") return (T)(object)false;
                return default;
            }

            if (target == typeof(int) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
            {
                return (T)(object)i;
            }

            if (target == typeof(long) && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l))
            {
                return (T)(object)l;
            }

            if (target == typeof(decimal) && decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var d))
            {
                return (T)(object)d;
            }

            if (target == typeof(double) && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var dbl))
            {
                return (T)(object)dbl;
            }
        }
        catch
        {
            return default;
        }

        return default;
    }

    private sealed class FlexibleBooleanConverter : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => ReadBoolean(ref reader);

        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options)
            => writer.WriteBooleanValue(value);
    }

    private sealed class FlexibleNullableBooleanConverter : JsonConverter<bool?>
    {
        public override bool? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                return null;
            }

            return ReadBoolean(ref reader);
        }

        public override void Write(Utf8JsonWriter writer, bool? value, JsonSerializerOptions options)
        {
            if (value.HasValue)
            {
                writer.WriteBooleanValue(value.Value);
            }
            else
            {
                writer.WriteNullValue();
            }
        }
    }

    private static bool ReadBoolean(ref Utf8JsonReader reader)
    {
        return reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            JsonTokenType.Number => reader.TryGetInt64(out var n) ? n != 0 : reader.GetDouble() != 0,
            JsonTokenType.String => ParseBooleanString(reader.GetString()),
            _ => throw new JsonException($"无法将 JSON {reader.TokenType} 转为布尔值。")
        };
    }

    private static bool ParseBooleanString(string? raw)
    {
        if (bool.TryParse(raw, out var parsed))
        {
            return parsed;
        }

        if (string.Equals(raw, "1", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(raw, "0", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new JsonException($"无法将 \"{raw}\" 转为布尔值。");
    }
}

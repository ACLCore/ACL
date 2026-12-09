using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// Schema 属性值的强制类型化。只给归一化入口用，不要在每个活动里再抄一份。
/// </summary>
public static class ActivityPropertyCoercion
{
    public static JsonNode? Coerce(ActivityPropertyType type, JsonNode? node)
    {
        if (node == null)
        {
            return null;
        }

        if (type == ActivityPropertyType.KeyValueList)
        {
            return CoerceKeyValueList(node);
        }

        if (type == ActivityPropertyType.JsonArray)
        {
            return CoerceJsonArray(node);
        }

        return CoerceFromString(type, ReadRaw(node));
    }

    public static JsonNode? CoerceFromString(ActivityPropertyType type, string? raw)
    {
        if (raw == null)
        {
            return null;
        }

        switch (type)
        {
            case ActivityPropertyType.Integer:
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
                {
                    return JsonValue.Create(i);
                }
                return null;
            case ActivityPropertyType.Boolean:
                if (bool.TryParse(raw, out var b))
                {
                    return JsonValue.Create(b);
                }
                if (raw == "1") return JsonValue.Create(true);
                if (raw == "0") return JsonValue.Create(false);
                // 和 Integer 一致：认不出来就当没填，让归一化回落到 Schema 的 DefaultValue，
                // 而不是悄悄写死成 false 把默认值盖掉
                return null;
            case ActivityPropertyType.JsonArray:
                try
                {
                    return JsonNode.Parse(raw) is JsonArray parsed ? parsed : null;
                }
                catch (JsonException)
                {
                    return null;
                }
            default:
                return JsonValue.Create(raw);
        }
    }

    private static JsonNode? CoerceJsonArray(JsonNode node)
    {
        if (node is JsonArray array)
        {
            return array.DeepClone();
        }

        return CoerceFromString(ActivityPropertyType.JsonArray, ReadRaw(node));
    }

    private static JsonNode? CoerceKeyValueList(JsonNode node)
    {
        if (node is JsonArray array)
        {
            return array.DeepClone();
        }

        var raw = ReadRaw(node);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(raw) is JsonArray parsed ? parsed : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string ReadRaw(JsonNode node)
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
}

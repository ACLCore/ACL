using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ACLPlugins.Content
{
    /// <summary>
    /// 内容文档专用的 JSON 配置：保留 PascalCase 键名、写出 null（Apply 时才能把清空的值合并回去）、枚举按名字。
    /// 与 HTTP 的 camelCase 配置不同：这里序列化后的 JSON 直接存入数据库，键名保持部件名 / 属性名。
    /// </summary>
    public static class ContentJson
    {
        public static JsonSerializerOptions Options { get; } = CreateOptions();

        private static JsonSerializerOptions CreateOptions()
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = null,
                NumberHandling = JsonNumberHandling.AllowReadingFromString,
                DefaultIgnoreCondition = JsonIgnoreCondition.Never,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                ReferenceHandler = ReferenceHandler.IgnoreCycles
            };
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }

        public static JsonObject ToJsonObject(object value, Type? type = null)
        {
            var node = JsonSerializer.SerializeToNode(value, type ?? value.GetType(), Options);
            return node as JsonObject ?? new JsonObject();
        }

        public static T? ToObject<T>(JsonNode? node)
            => node == null ? default : node.Deserialize<T>(Options);

        public static object? ToObject(JsonNode? node, Type type)
            => node == null ? null : node.Deserialize(type, Options);

        public static JsonObject Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new JsonObject();
            try
            {
                return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
            }
            catch (JsonException)
            {
                return new JsonObject();
            }
        }

        /// <summary>
        /// 把 <paramref name="source"/> 的键合并进 <paramref name="target"/>：同名对象递归合并，其他值（含数组）整体替换。
        /// </summary>
        public static void Merge(JsonObject target, JsonObject source)
        {
            ArgumentNullException.ThrowIfNull(target);
            ArgumentNullException.ThrowIfNull(source);

            foreach (var pair in source.ToList())
            {
                if (pair.Value is JsonObject sourceObject && target[pair.Key] is JsonObject targetObject)
                {
                    Merge(targetObject, sourceObject);
                    continue;
                }

                target[pair.Key] = pair.Value?.DeepClone();
            }
        }
    }
}

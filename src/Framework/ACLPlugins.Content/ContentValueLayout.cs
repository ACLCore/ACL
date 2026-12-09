using ACL.SharedEntities;
using System.Globalization;
using System.Text.Json.Nodes;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;

namespace ACLPlugins.Core.Content
{
    /// <summary>
    /// 模型自己的字段在库里是扁平的：{"Site":"车间01","Port":8080}。
    /// 内存里仍是部件.字段.属性，读的时候展开，写的时候收平。挂上去的组件保持原样。
    /// </summary>
    public static class ContentValueLayout
    {
        /// <summary>
        /// 值索引里的文本：小写（不随区域变化），按 UTF-8 截到 <see cref="ContentValueRecord.TextMaxBytes"/> 字节，
        /// 只在字符边界截断（不拆开代理对）。写入和筛选两边都过这一道，比较才一致。
        /// </summary>
        public static string IndexText(string value)
        {
            var lower = value.ToLowerInvariant();
            if (System.Text.Encoding.UTF8.GetByteCount(lower) <= ContentValueRecord.TextMaxBytes)
                return lower;
            var bytes = 0;
            var end = 0;
            while (end < lower.Length)
            {
                var width = char.IsHighSurrogate(lower[end]) && end + 1 < lower.Length && char.IsLowSurrogate(lower[end + 1]) ? 2 : 1;
                var size = System.Text.Encoding.UTF8.GetByteCount(lower.AsSpan(end, width));
                if (bytes + size > ContentValueRecord.TextMaxBytes) break;
                bytes += size;
                end += width;
            }
            return lower[..end];
        }

        public static JsonObject Flatten(JsonObject data, ContentTypeDefinition? type)
        {
            if (type == null) return (JsonObject)data.DeepClone();
            var flat = new JsonObject();
            foreach (var part in type.Parts)
            {
                if (data[part.Name] is not JsonObject partObject)
                    continue;
                if (IsOwn(type, part))
                {
                    foreach (var field in part.PartDefinition.Fields)
                    {
                        if (partObject[field.Name] is not JsonObject fieldObject) continue;
                        var value = Unwrap(field.FieldDefinition.Name, fieldObject);
                        if (value != null) flat[field.Name] = value;
                    }
                }
                else
                {
                    flat[part.Name] = (JsonObject)partObject.DeepClone();
                }
            }

            return flat;
        }

        public static void Expand(ContentItem item, ContentTypeDefinition? type)
        {
            if (type == null) return;
            var own = type.Parts.FirstOrDefault(part => IsOwn(type, part));
            if (own == null) return;

            var source = item.Data;
            var nested = new JsonObject();
            foreach (var entry in source)
            {
                if (entry.Value is JsonObject obj)
                    nested[entry.Key] = (JsonObject)obj.DeepClone();
            }

            var partObject = nested[own.Name] as JsonObject ?? new JsonObject();
            foreach (var field in own.PartDefinition.Fields)
            {
                if (source[field.Name] is not JsonNode value || value is JsonObject) continue;
                partObject[field.Name] = Wrap(field.FieldDefinition.Name, value);
            }

            if (partObject.Count > 0)
                nested[own.Name] = partObject;
            item.Data = nested;
            item.Elements.Clear();
        }

        public static string? ValueProperty(string fieldType) => fieldType switch
        {
            nameof(TextField) => nameof(TextField.Text),
            nameof(ContentPickerField) => nameof(ContentPickerField.Codes),
            nameof(DictPickerField) => nameof(DictPickerField.Codes),
            nameof(EntityPickerField) => nameof(EntityPickerField.Ids),
            nameof(TaxonomyField) => nameof(TaxonomyField.Ids),
            _ => "Value"
        };

        private static bool IsOwn(ContentTypeDefinition type, ContentTypePartDefinition part)
            => string.Equals(part.Name, type.Name, StringComparison.OrdinalIgnoreCase)
               && string.Equals(part.PartDefinition.Name, type.Name, StringComparison.OrdinalIgnoreCase);

        private static JsonNode? Unwrap(string fieldType, JsonObject field)
        {
            var name = ValueProperty(fieldType);
            return field[name]?.DeepClone();
        }

        private static JsonObject Wrap(string fieldType, JsonNode value)
            => new() { [ValueProperty(fieldType)] = value.DeepClone() };

        public static bool TryNumber(JsonNode? node, out decimal number)
        {
            number = 0;
            if (node is not JsonValue value) return false;
            if (value.TryGetValue<decimal>(out number)) return true;
            if (value.TryGetValue<double>(out var floating))
            {
                number = Convert.ToDecimal(floating, CultureInfo.InvariantCulture);
                return true;
            }
            if (value.TryGetValue<long>(out var whole))
            {
                number = whole;
                return true;
            }
            return value.TryGetValue<string>(out var text)
                && decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out number);
        }

        public static bool TryAt(JsonNode? node, out DateTime at)
        {
            at = default;
            if (node is not JsonValue value) return false;
            if (value.TryGetValue<DateTime>(out at))
            {
                at = NormalizeAt(at);
                return true;
            }

            if (!value.TryGetValue<string>(out var text) || !TryParseAt(text, out at))
                return false;
            return true;
        }

        /// <summary>筛选和 Reduce 分组用同一串字面量，避免 SQLite 把时间列存成另一种格式后对不上。</summary>
        public static bool TryParseAt(string? raw, out DateTime at)
        {
            at = default;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at))
                return false;
            at = NormalizeAt(at);
            return true;
        }

        public static string FormatAt(DateTime at)
            => NormalizeAt(at).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

        private static DateTime NormalizeAt(DateTime at)
        {
            var utc = at.Kind == DateTimeKind.Local ? at.ToUniversalTime() : DateTime.SpecifyKind(at, DateTimeKind.Utc);
            var ticks = utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMillisecond);
            return new DateTime(ticks, DateTimeKind.Utc);
        }
    }
}

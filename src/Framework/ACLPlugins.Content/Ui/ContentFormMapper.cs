using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using ACLPlugins.Content;

namespace ACLPlugins.Core.Content.Ui
{
    /// <summary>
    /// 内容项 Data（嵌套：部件 → 字段 → 值）与表单扁平模型（"Part.Field" → 值）互转。
    /// 路径由 <see cref="ContentUiProperty.ValuePath"/> 给出，前端不需要知道字段类型内部结构。
    /// </summary>
    public static class ContentFormMapper
    {
        public static JsonObject ToForm(ContentItem item, ContentUiMeta meta)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(meta);
            item.ApplyAll();

            var form = new JsonObject();
            foreach (var prop in meta.UiConfig.DetailProperties)
            {
                if (ContentBuiltinFields.IsCode(meta.ContentType, prop.PropertyName))
                {
                    form[prop.PropertyName] = item.Code;
                    continue;
                }
                if (ContentBuiltinFields.IsName(meta.ContentType, prop.PropertyName))
                {
                    form[prop.PropertyName] = item.Name;
                    continue;
                }

                var fallback = prop.DefaultValue as JsonNode;
                var node = Resolve(item.Data, prop.ValuePath)?.DeepClone() ?? fallback?.DeepClone();
                form[prop.PropertyName] = node;
            }

            return form;
        }

        /// <summary>把表单值写回 Data；表单里没出现的键一律保留。</summary>
        public static void ApplyForm(ContentItem item, ContentUiMeta meta, JsonObject form)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(meta);
            ArgumentNullException.ThrowIfNull(form);
            form = AsCaseSensitive(form);

            // 类型化视图在 ApplyAll 时会覆盖 JSON，先清掉让 Data 成为唯一事实
            item.Elements.Clear();

            foreach (var prop in meta.UiConfig.DetailProperties)
            {
                if (!TryGetFormValue(form, prop.PropertyName, out var raw)) continue;

                if (ContentBuiltinFields.IsCode(meta.ContentType, prop.PropertyName))
                {
                    if (raw is JsonValue cv && cv.TryGetValue<string>(out var codeStr) && !string.IsNullOrWhiteSpace(codeStr))
                    {
                        item.Code = codeStr.Trim();
                    }
                }
                else if (ContentBuiltinFields.IsName(meta.ContentType, prop.PropertyName))
                {
                    if (raw is JsonValue nv && nv.TryGetValue<string>(out var nameStr))
                    {
                        item.Name = nameStr;
                    }
                }

                if (prop.ValuePath.Length == 0) continue;

                var container = item.Data;
                for (var i = 0; i < prop.ValuePath.Length - 1; i++)
                {
                    var key = prop.ValuePath[i];
                    if (container[key] is not JsonObject next)
                    {
                        next = new JsonObject();
                        container[key] = next;
                    }
                    container = next;
                }

                container[prop.ValuePath[^1]] = Coerce(raw, prop.ValueKind);
            }
        }

        /// <summary>
        /// HTTP 绑定用的是大小写不敏感的 JsonObject。表单会同时带 Device.Ip 和 device.Ip，
        /// 在不敏感字典里这是同一个键，ContainsKey / 枚举会抛重复键。按原文重新解析成大小写敏感对象。
        /// </summary>
        private static JsonObject AsCaseSensitive(JsonObject form)
        {
            return JsonNode.Parse(form.ToJsonString()) as JsonObject ?? new JsonObject();
        }

        private static bool TryGetFormValue(JsonObject form, string propertyName, out JsonNode? value)
        {
            if (form.ContainsKey(propertyName))
            {
                value = form[propertyName];
                return true;
            }

            // EntityFormBody 会同时写入首字母小写的键
            var camel = char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
            if (form.ContainsKey(camel))
            {
                value = form[camel];
                return true;
            }

            value = null;
            return false;
        }

        /// <summary>
        /// 下拉框会把看起来像数字的选项值交成数字。引用字段要的是字符串，这里统一转回去。
        /// </summary>
        private static JsonArray StringifyElements(JsonArray array)
        {
            var result = new JsonArray();
            foreach (var item in array)
            {
                if (item is not JsonValue value)
                {
                    if (item != null) result.Add(item.DeepClone());
                    continue;
                }

                var text = AsText(value);
                if (text != null) result.Add(text);
            }
            return result;
        }

        private static string? AsText(JsonValue value)
        {
            if (value.TryGetValue<string>(out var text)) return text;
            if (value.TryGetValue<long>(out var whole)) return whole.ToString(CultureInfo.InvariantCulture);
            if (value.TryGetValue<decimal>(out var number)) return number.ToString(CultureInfo.InvariantCulture);
            if (value.TryGetValue<double>(out var floating)) return floating.ToString(CultureInfo.InvariantCulture);
            var raw = value.ToJsonString();
            return string.IsNullOrEmpty(raw) ? null : raw.Trim('"');
        }

        private static JsonNode? Resolve(JsonObject data, string[] path)
        {
            JsonNode? current = data;
            foreach (var key in path)
            {
                if (current is not JsonObject obj) return null;
                current = obj[key];
                if (current == null) return null;
            }

            return current;
        }

        private static JsonNode? Coerce(JsonNode? raw, string valueKind)
        {
            if (raw == null) return null;
            if (raw is JsonValue v && v.TryGetValue<string>(out var s) && string.IsNullOrWhiteSpace(s) && valueKind != "string")
            {
                return null;
            }

            switch (valueKind)
            {
                case "number":
                    if (raw is JsonValue nv)
                    {
                        if (nv.TryGetValue<decimal>(out var d)) return JsonValue.Create(d);
                        if (nv.TryGetValue<double>(out var dbl)) return JsonValue.Create(Convert.ToDecimal(dbl, CultureInfo.InvariantCulture));
                        if (nv.TryGetValue<long>(out var l)) return JsonValue.Create((decimal)l);
                        if (nv.TryGetValue<int>(out var i)) return JsonValue.Create((decimal)i);
                        if (nv.TryGetValue<string>(out var ns) && decimal.TryParse(ns, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                            return JsonValue.Create(parsed);
                    }
                    return raw.DeepClone();
                case "boolean":
                    if (raw is JsonValue bv)
                    {
                        if (bv.TryGetValue<bool>(out var b)) return JsonValue.Create(b);
                        if (bv.TryGetValue<string>(out var bs))
                        {
                            return JsonValue.Create(string.Equals(bs, "true", StringComparison.OrdinalIgnoreCase) || bs == "1");
                        }
                        if (bv.TryGetValue<int>(out var bi)) return JsonValue.Create(bi != 0);
                    }
                    return raw.DeepClone();
                case "datetime":
                    if (raw is JsonValue dv && dv.TryGetValue<string>(out var ds))
                    {
                        return DateTime.TryParse(ds, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal, out var dt)
                            ? JsonValue.Create(dt)
                            : JsonValue.Create(ds);
                    }
                    return raw.DeepClone();
                case "array":
                    if (raw is JsonArray existing) return StringifyElements(existing);
                    if (raw is JsonValue av && av.TryGetValue<string>(out var asv))
                    {
                        return new JsonArray(asv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
                    }
                    if (raw is JsonValue scalar)
                    {
                        var one = AsText(scalar);
                        return one == null ? new JsonArray() : new JsonArray(JsonValue.Create(one));
                    }
                    return new JsonArray(raw.DeepClone());
                default:
                    if (raw is JsonValue sv && !sv.TryGetValue<string>(out _))
                    {
                        return JsonValue.Create(sv.ToJsonString().Trim('"'));
                    }
                    return raw.DeepClone();
            }
        }
    }
}

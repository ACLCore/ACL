using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ACLPlugins.Content;
using ACLPlugins.Content.Handlers;
using ValidationMessages = ACLPlugins.Core.Framework.Validation.ValidationMessages;

namespace ACLPlugins.Core.Content.Handlers
{
    /// <summary>
    /// 代码部件的 JSON 校验：先逐个属性检查能否转成声明的类型（值类型不能为空），都能转再跑 DataAnnotations。
    /// 内容项和站点设置节共用。错误的 MemberName 形如 "PartName.Property"，与表单 propertyName 一致。
    /// </summary>
    public static class ContentPartValidator
    {
        public static void Validate(Type partType, string partName, JsonObject? json, ContentValidateResult result)
        {
            ArgumentNullException.ThrowIfNull(partType);
            ArgumentNullException.ThrowIfNull(result);
            if (json == null) return;

            var before = result.Errors.Count;
            foreach (var property in DeclaredProperties(partType))
            {
                if (!TryGetValue(json, property.Name, out var node)) continue;
                var member = $"{partName}.{property.Name}";
                if (node == null)
                {
                    if (property.PropertyType.IsValueType && Nullable.GetUnderlyingType(property.PropertyType) == null)
                        result.Fail(ValidationMessages.Text(partType.Assembly, ValidationMessages.Required, Label(property)), member);
                    continue;
                }

                try
                {
                    node.Deserialize(property.PropertyType, ContentJson.Options);
                }
                catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
                {
                    result.Fail(ValidationMessages.Text(partType.Assembly, ValidationMessages.Format, Label(property)), member);
                }
            }
            if (result.Errors.Count > before) return;

            var part = ContentJson.ToObject(json, partType);
            if (part == null) return;
            foreach (var property in DeclaredProperties(partType))
            {
                var value = property.GetValue(part);
                var context = new ValidationContext(part) { MemberName = property.Name, DisplayName = Label(property) };
                foreach (var attribute in property.GetCustomAttributes<ValidationAttribute>())
                {
                    var r = attribute.GetValidationResult(value, context);
                    if (r != ValidationResult.Success)
                        result.Fail(ValidationMessages.For(partType.Assembly, attribute, Label(property), r?.ErrorMessage), $"{partName}.{property.Name}");
                }
            }
        }

        private static IEnumerable<PropertyInfo> DeclaredProperties(Type partType)
            => partType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanWrite
                    && p.GetIndexParameters().Length == 0
                    && p.DeclaringType != typeof(ContentElement)
                    && p.DeclaringType != typeof(ContentPart));

        private static bool TryGetValue(JsonObject json, string name, out JsonNode? node)
        {
            foreach (var pair in json)
            {
                if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    node = pair.Value;
                    return true;
                }
            }
            node = null;
            return false;
        }

        private static string Label(PropertyInfo property)
            => property.GetCustomAttribute<DisplayAttribute>()?.Name ?? property.Name;
    }
}

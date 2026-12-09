using System.Text.Json.Nodes;
using ACLPlugins.Content;
using ACLPlugins.Content.Handlers;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content.Ui;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;

namespace ACLPlugins.Core.Content.Handlers
{
    /// <summary>
    /// 内建校验：代码部件走 <see cref="ContentPartValidator"/>；管理员字段按表单元数据（<see cref="ContentUiMetaBuilder"/>）查必填、长度、范围和选项，
    /// 前端和后端用的是同一份规则。
    /// 错误的 MemberName 形如 "PartName.Field"，与表单 propertyName 一致，前端可以定位到格子。
    /// </summary>
    public sealed class DefaultContentValidationHandler : ContentHandlerBase
    {
        private readonly IContentDefinitionManager _definitions;
        private readonly ContentTypeActivators _activators;
        private readonly ContentUiMetaBuilder _ui;

        public DefaultContentValidationHandler(IContentDefinitionManager definitions, ContentTypeActivators activators, ContentUiMetaBuilder ui)
        {
            _definitions = definitions;
            _activators = activators;
            _ui = ui;
        }

        public override async Task ValidatingAsync(ValidateContentContext context)
        {
            var item = context.ContentItem;
            if (string.IsNullOrWhiteSpace(item.ContentType))
            {
                context.ContentValidateResult.Fail("内容类型不能为空。", nameof(ContentItem.ContentType));
                return;
            }

            var type = await _definitions.GetTypeDefinitionAsync(item.ContentType);
            if (type == null)
            {
                context.ContentValidateResult.Fail($"内容类型 [{item.ContentType}] 未定义。", nameof(ContentItem.ContentType));
                return;
            }

            item.ApplyAll();
            var ownPart = type.Parts.FirstOrDefault(p => string.Equals(p.Name, type.Name, StringComparison.OrdinalIgnoreCase));
            if (ownPart != null)
            {
                if (item.Data[ownPart.Name] is not JsonObject ownObj)
                {
                    ownObj = new JsonObject();
                    item.Data[ownPart.Name] = ownObj;
                }

                if (!string.IsNullOrWhiteSpace(item.Code))
                {
                    if (ownObj["Code"] is not JsonObject codeObj) { codeObj = new JsonObject(); ownObj["Code"] = codeObj; }
                    codeObj["Text"] = item.Code;
                }
                else if (ownObj["Code"] is JsonObject codeObj && codeObj["Text"] is JsonValue cv && cv.TryGetValue<string>(out var ct) && !string.IsNullOrWhiteSpace(ct))
                {
                    item.Code = ct.Trim();
                }

                if (!string.IsNullOrWhiteSpace(item.Name))
                {
                    if (ownObj["Name"] is not JsonObject nameObj) { nameObj = new JsonObject(); ownObj["Name"] = nameObj; }
                    nameObj["Text"] = item.Name;
                }
                else if (ownObj["Name"] is JsonObject nameObj && nameObj["Text"] is JsonValue nv && nv.TryGetValue<string>(out var nt))
                {
                    item.Name = nt;
                }
            }

            // 自有部件上必填的编码字段走「{0}不能为空」。没有这个字段时，编码仍是内容项的键，这里补上同一条，中英文都用这句模板。
            var codeRequiredOnForm = ownPart != null && ownPart.PartDefinition.Fields.Any(field =>
                string.Equals(field.Name, "Code", StringComparison.OrdinalIgnoreCase)
                && _ui.BuildField(ownPart.Name, field).IsRequired);
            if (string.IsNullOrWhiteSpace(item.Code) && !codeRequiredOnForm)
                context.ContentValidateResult.Fail(ValidationMessages.Text(null, ValidationMessages.Required, "编码"), nameof(ContentItem.Code));

            foreach (var typePart in type.Parts)
            {
                if (item.Data[typePart.Name] is not JsonObject)
                    continue;

                var partType = _activators.GetPartType(typePart.PartDefinition.Name);
                if (partType != typeof(ContentPart))
                    ContentPartValidator.Validate(partType, typePart.Name, item.Data[typePart.Name] as JsonObject, context.ContentValidateResult);

                foreach (var field in typePart.PartDefinition.Fields)
                    ValidateField(_ui.BuildField(typePart.Name, field), item.Data, context.ContentValidateResult, item);
            }
        }

        private static void ValidateField(ContentUiProperty prop, JsonObject data, ContentValidateResult result, ContentItem item)
        {
            JsonNode? value;
            if (ContentBuiltinFields.IsCode(item.ContentType, prop.PropertyName))
            {
                value = !string.IsNullOrWhiteSpace(item.Code) ? (JsonNode)item.Code : Resolve(data, prop.ValuePath);
            }
            else if (ContentBuiltinFields.IsName(item.ContentType, prop.PropertyName))
            {
                value = !string.IsNullOrWhiteSpace(item.Name) ? (JsonNode)item.Name : Resolve(data, prop.ValuePath);
            }
            else
            {
                value = Resolve(data, prop.ValuePath);
            }
            if (IsEmpty(value))
            {
                if (prop.IsRequired) result.Fail(ValidationMessages.Text(null, ValidationMessages.Required, prop.Label), prop.PropertyName);
                return;
            }

            foreach (var rule in prop.ValidationRules)
            {
                var broken = rule.Kind switch
                {
                    UiValidationKind.Range => AsNumber(value) is { } n
                        && ((rule.Min is decimal min && n < min) || (rule.Max is decimal max && n > max)),
                    UiValidationKind.MaxLength => rule.Max is int limit && AsText(value).Length > limit,
                    _ => false
                };
                if (broken) result.Fail(rule.Message, prop.PropertyName);
            }

            if (prop.EditorType == "Dropdown" && prop.EnumOptions is { Count: > 0 } options)
            {
                var text = AsText(value);
                if (!options.Any(o => string.Equals(o.Key, text, StringComparison.Ordinal)))
                    result.Fail(ValidationMessages.Text(null, ValidationMessages.NotInOptions, prop.Label, text), prop.PropertyName);
            }
        }

        private static JsonNode? Resolve(JsonObject data, string[] path)
        {
            JsonNode? current = data;
            foreach (var key in path)
            {
                if (current is not JsonObject obj) return null;
                current = obj[key];
            }
            return current;
        }

        private static bool IsEmpty(JsonNode? value) => value switch
        {
            null => true,
            JsonArray array => array.Count == 0,
            JsonValue v when v.TryGetValue<string>(out var s) => string.IsNullOrWhiteSpace(s),
            _ => false
        };

        private static decimal? AsNumber(JsonNode value)
            => value is JsonValue v && v.TryGetValue<decimal>(out var d) ? d : null;

        private static string AsText(JsonNode value)
            => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : value.ToJsonString().Trim('"');
    }
}

using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.DataSources;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ValidationMessages = ACLPlugins.Core.Framework.Validation.ValidationMessages;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;

namespace ACLPlugins.Core.Content.Ui
{
    /// <summary>
    /// 把 <see cref="ContentTypeDefinition"/> 投影为前端表单元数据。
    /// 动态字段按字段类型与字段设置翻译；代码部件（已 AddContentPart 的 CLR 类型）按反射翻译，
    /// Display/Required/Range 规则与 PageConfigOptions.BuildFieldSpecsFromType 一致。
    /// </summary>
    public sealed class ContentUiMetaBuilder
    {
        private readonly IContentDefinitionManager _definitions;
        private readonly ContentTypeActivators _activators;

        public ContentUiMetaBuilder(IContentDefinitionManager definitions, ContentTypeActivators activators)
        {
            _definitions = definitions;
            _activators = activators;
        }

        public async Task<ContentUiMeta?> BuildAsync(string contentType)
        {
            var definition = await _definitions.GetTypeDefinitionAsync(contentType);
            return definition == null ? null : Build(definition);
        }

        public ContentUiMeta Build(ContentTypeDefinition definition)
        {
            ArgumentNullException.ThrowIfNull(definition);
            var typeSettings = definition.GetSettings<ContentTypeSettings>();
            var common = definition.GetSettings<ContentSettings>();

            var meta = new ContentUiMeta
            {
                ContentType = definition.Name,
                DisplayName = string.IsNullOrWhiteSpace(definition.DisplayName) ? definition.Name : definition.DisplayName,
                Creatable = typeSettings.Creatable,
                Listable = typeSettings.Listable,
                Description = typeSettings.Description,
                Category = typeSettings.Category,
                IsSystemDefined = common.IsSystemDefined
            };
            meta.UiConfig.EntityName = $"Content.{definition.Name}";
            meta.UiConfig.DomainName = meta.DisplayName;

            var orderedParts = definition.Parts
                .Select((p, index) => (Part: p, Index: index, Position: ParsePosition(p.GetSettings<ContentTypePartSettings>().Position)))
                .OrderBy(x => x.Position ?? int.MaxValue)
                .ThenBy(x => x.Index)
                .Select(x => x.Part)
                .ToList();

            // 只有隐式同名部件时不分组，表单就是一张平铺的卡片
            var useGroups = orderedParts.Count > 1
                || orderedParts.Any(p => !string.Equals(p.Name, definition.Name, StringComparison.Ordinal));

            foreach (var typePart in orderedParts)
            {
                var groupName = useGroups ? ResolvePartDisplayName(typePart) : null;
                var props = BuildPartProperties(definition.Name, typePart, groupName);
                if (props.Count == 0) continue;

                if (groupName != null)
                {
                    meta.UiConfig.Groups.Add(new ViewGroupMeta
                    {
                        Name = groupName,
                        Description = typePart.GetSettings<ContentTypePartSettings>().Description
                            ?? typePart.PartDefinition.GetSettings<ContentPartSettings>().Description,
                        Style = meta.UiConfig.DefaultGroupStyle
                    });
                }

                meta.UiConfig.DetailProperties.AddRange(props);
            }

            meta.ListColumns = meta.UiConfig.DetailProperties
                .Where(p => p.ValueKind != "array" && p.EditorType != "Memo" && p.EditorType != "Password")
                .Take(8)
                .ToList();

            return meta;
        }

        private List<ContentUiProperty> BuildPartProperties(string contentType, ContentTypePartDefinition typePart, string? groupName)
        {
            var partName = typePart.Name;
            var partDefinition = typePart.PartDefinition;
            var result = new List<ContentUiProperty>();

            var clrType = _activators.IsRegisteredPart(partDefinition.Name) ? _activators.GetPartType(partDefinition.Name) : null;
            if (clrType != null && clrType != typeof(ContentPart))
            {
                result.AddRange(BuildCodePartProperties(partName, clrType, groupName));
            }

            var orderedFields = partDefinition.Fields
                .Select((f, index) => (Field: f, Index: index, Position: ParsePosition(f.GetSettings<ContentPartFieldSettings>().Position)))
                .OrderBy(x => x.Position ?? int.MaxValue)
                .ThenBy(x => x.Index)
                .Select(x => x.Field);

            foreach (var field in orderedFields)
            {
                var built = BuildField(partName, field, groupName);
                if (ContentBuiltinFields.IsCode(contentType, built.PropertyName))
                    built.IsReadonlyOnUpdate = true;
                result.Add(built);
            }

            return result;
        }

        /// <summary>一个管理员字段的表单元数据；保存校验也按这份元数据查必填、长度、范围和选项。</summary>
        internal ContentUiProperty BuildField(string partName, ContentPartFieldDefinition field, string? groupName = null)
        {
            var settings = field.GetSettings<ContentPartFieldSettings>();
            var fieldType = field.FieldDefinition.Name;
            var prop = new ContentUiProperty
            {
                PropertyName = $"{partName}.{field.Name}",
                Label = string.IsNullOrWhiteSpace(settings.DisplayName) ? field.Name : settings.DisplayName!,
                IsRequired = settings.Required,
                Info = settings.Hint ?? settings.Description,
                Group = groupName,
                Filterable = settings.Filterable,
                Placeholder = settings.Placeholder
            };

            string valueName;
            switch (fieldType)
            {
                case nameof(TextField):
                {
                    var text = field.GetSettings<TextFieldSettings>();
                    prop.EditorType = text.Password ? "Password" : text.Multiline ? "Memo" : "Text";
                    prop.ColSpan = text.Multiline ? 2 : 1;
                    AddLengthRule(prop, text.MaxLength);
                    valueName = nameof(TextField.Text);
                    break;
                }
                case nameof(NumericField):
                {
                    var numeric = field.GetSettings<NumericFieldSettings>();
                    prop.EditorType = "Number";
                    AddRangeRules(prop, numeric.Minimum, numeric.Maximum);
                    valueName = nameof(NumericField.Value);
                    break;
                }
                case nameof(BooleanField):
                    prop.EditorType = "Bool";
                    valueName = nameof(BooleanField.Value);
                    break;
                case nameof(DateTimeField):
                    prop.EditorType = "DateTime";
                    valueName = nameof(DateTimeField.Value);
                    break;
                case nameof(EnumField):
                    prop.EditorType = "Dropdown";
                    prop.EnumOptions = field.GetSettings<EnumFieldSettings>().Options
                        .Select(o => new EnumOption { Key = o.Value, RawValue = o.Value, Label = string.IsNullOrWhiteSpace(o.Label) ? o.Value : o.Label })
                        .ToList();
                    valueName = nameof(EnumField.Value);
                    break;
                case nameof(ContentPickerField):
                {
                    var picker = field.GetSettings<ContentPickerFieldSettings>();
                    var types = picker.DisplayedContentTypes?.Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
                    UseContentSelection(prop, types, picker.Multiple);
                    valueName = nameof(ContentPickerField.Codes);
                    break;
                }
                case nameof(DictPickerField):
                {
                    var dict = field.GetSettings<DictPickerFieldSettings>();
                    var types = string.IsNullOrWhiteSpace(dict.GroupCode)
                        ? null
                        : new[] { ContentDefinitionService.TypeNameForGroup(dict.GroupCode) };
                    UseContentSelection(prop, types, dict.Multiple);
                    valueName = nameof(DictPickerField.Codes);
                    break;
                }
                case nameof(EntityPickerField):
                {
                    var entity = field.GetSettings<EntityPickerFieldSettings>();
                    ArgumentException.ThrowIfNullOrWhiteSpace(entity.EntityName);
                    prop.EditorType="Selection";
                    prop.Selection=new SelectionBindingMetadata {
                        SourceKey=entity.EntityName,TargetType=typeof(string[]),
                        Storage="array",Multiple=entity.Multiple
                    };
                    valueName = nameof(EntityPickerField.Ids);
                    break;
                }
                case nameof(TaxonomyField):
                {
                    var tax = field.GetSettings<TaxonomyFieldSettings>();
                    ArgumentException.ThrowIfNullOrWhiteSpace(tax.TaxonomyCode);
                    prop.EditorType="Selection";
                    prop.Selection=new SelectionBindingMetadata {
                        SourceKey="TaxonomyTerm.ById",
                        ResultType=typeof(TaxonomyTermOption),TargetType=typeof(string[]),
                        Storage="array",Multiple=tax.Multiple,MustBeLeaf=tax.MustBeLeaf,
                        ParameterMappings=[new("taxonomyCode","",true,"String",tax.TaxonomyCode)]
                    };
                    valueName = nameof(TaxonomyField.Ids);
                    break;
                }
                default:
                {
                    // 自定义字段类型：取第一个可写标量属性作为值；没有就当作 Value 文本
                    var clr = _activators.IsRegisteredField(fieldType) ? _activators.GetFieldType(fieldType) : null;
                    var valueProp = clr?.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                        .FirstOrDefault(p => p.CanRead && p.CanWrite && IsSupportedScalar(p.PropertyType));
                    if (valueProp != null) ApplyClrType(prop, valueProp.PropertyType);
                    valueName = valueProp?.Name ?? "Value";
                    break;
                }
            }

            prop.ValuePath = new[] { partName, field.Name, valueName };
            if (!string.IsNullOrEmpty(settings.DefaultValue))
            {
                prop.DefaultValue = CoerceDefault(settings.DefaultValue!, prop.ValueKind);
            }

            return prop;
        }

        private static IEnumerable<ContentUiProperty> BuildCodePartProperties(string partName, Type clrType, string? groupName)
        {
            object? sample = null;
            try { sample = Activator.CreateInstance(clrType); } catch { /* 无参构造缺失时没有默认值 */ }

            foreach (var prop in clrType.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (!prop.CanRead || !prop.CanWrite || prop.GetIndexParameters().Length > 0) continue;
                if (!IsSupportedScalar(prop.PropertyType)) continue;

                var display = prop.GetCustomAttribute<DisplayAttribute>();
                var range = prop.GetCustomAttribute<RangeAttribute>();
                var maxLength = prop.GetCustomAttribute<StringLengthAttribute>()?.MaximumLength
                    ?? prop.GetCustomAttribute<MaxLengthAttribute>()?.Length;
                var defaultAttr = prop.GetCustomAttribute<DefaultValueAttribute>();

                object? defaultValue = defaultAttr?.Value;
                if (defaultValue == null && sample != null)
                {
                    try { defaultValue = prop.GetValue(sample); } catch { /* ignore */ }
                }

                var ui = new ContentUiProperty
                {
                    PropertyName = $"{partName}.{prop.Name}",
                    Label = !string.IsNullOrWhiteSpace(display?.Name) ? display!.Name! : prop.Name,
                    Info = display?.Description,
                    IsRequired = prop.GetCustomAttribute<RequiredAttribute>() != null,
                    Group = groupName,
                    ValuePath = new[] { partName, prop.Name }
                };
                ApplyClrType(ui, prop.PropertyType);
                AddRangeRules(ui, ToDecimal(range?.Minimum), ToDecimal(range?.Maximum));
                AddLengthRule(ui, maxLength);

                if (defaultValue != null)
                {
                    ui.DefaultValue = JsonSerializer.SerializeToNode(defaultValue, ContentJson.Options);
                }

                yield return ui;
            }
        }

        private static void UseContentSelection(ContentUiProperty prop, IReadOnlyList<string>? types, bool multiple)
        {
            var names = string.Join(",", types ?? []);
            prop.EditorType = "Selection";
            prop.Selection = new SelectionBindingMetadata {
                SourceKey = "ContentItem", ResultType = typeof(ContentItemOption), TargetType = typeof(string[]),
                Storage = "array", Multiple = multiple,
                ParameterMappings = names.Length == 0 ? [] : [new("types", "", true, "String", names)]
            };
        }

        private static string ResolvePartDisplayName(ContentTypePartDefinition typePart)
        {
            var attached = typePart.GetSettings<ContentTypePartSettings>();
            if (!string.IsNullOrWhiteSpace(attached.DisplayName)) return attached.DisplayName!;
            var part = typePart.PartDefinition.GetSettings<ContentPartSettings>();
            if (!string.IsNullOrWhiteSpace(part.DisplayName)) return part.DisplayName!;
            return typePart.Name;
        }

        private static int? ParsePosition(string? position)
            => int.TryParse(position, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : null;

        private static decimal? ToDecimal(object? value)
        {
            if (value == null) return null;
            try { return Convert.ToDecimal(value, CultureInfo.InvariantCulture); }
            catch { return null; }
        }

        private static JsonNode? CoerceDefault(string raw, string valueKind)
        {
            switch (valueKind)
            {
                case "number":
                    return decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? JsonValue.Create(d) : null;
                case "boolean":
                    return bool.TryParse(raw, out var b) ? JsonValue.Create(b) : null;
                case "array":
                    return new JsonArray(raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
                default:
                    return JsonValue.Create(raw);
            }
        }

        private static bool IsSupportedScalar(Type type)
        {
            var t = Nullable.GetUnderlyingType(type) ?? type;
            return t == typeof(string) || t == typeof(bool) || t.IsEnum
                || t == typeof(DateTime) || t == typeof(DateTimeOffset)
                || PropertyEditorInference.IsNumeric(t);
        }

        /// <summary>共用实体页的类型推断。内容 JSON 里枚举存名字，所以选项值换成名字。</summary>
        private static void ApplyClrType(ContentUiProperty prop, Type type)
        {
            PropertyEditorInference.Apply(prop, type);
            prop.EnumOptions = prop.EnumOptions?
                .Select(o => new EnumOption { Key = o.Key, RawValue = o.Key, Label = o.Label })
                .ToList();
        }

        private static void AddRangeRules(ContentUiProperty prop, decimal? min, decimal? max)
        {
            if (min != null)
                prop.ValidationRules.Add(new UiValidationRuleMeta { Kind = UiValidationKind.Range, Min = min, Message = ValidationMessages.Text(null, ValidationMessages.Min, prop.Label, min) });
            if (max != null)
                prop.ValidationRules.Add(new UiValidationRuleMeta { Kind = UiValidationKind.Range, Max = max, Message = ValidationMessages.Text(null, ValidationMessages.Max, prop.Label, max) });
        }

        private static void AddLengthRule(ContentUiProperty prop, int? maxLength)
        {
            if (maxLength is > 0)
                prop.ValidationRules.Add(new UiValidationRuleMeta { Kind = UiValidationKind.MaxLength, Max = maxLength, Message = ValidationMessages.Text(null, ValidationMessages.MaxLength, prop.Label, maxLength) });
        }
    }
}

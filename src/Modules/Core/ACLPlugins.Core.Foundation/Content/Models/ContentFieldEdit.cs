using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Content.Metadata;

namespace ACLPlugins.Core.Foundation.Content.Models
{
    /// <summary>字段定义 ↔ 编辑模型。设置按类型名整块写回，已有的位置等键先读出来再改。</summary>
    public static class ContentFieldEdit
    {
        public static ContentFieldEditModel From(ContentPartFieldDefinition field, IReadOnlyList<string> fieldTypes)
        {
            var common = field.GetSettings<ContentPartFieldSettings>();
            var model = new ContentFieldEditModel
            {
                IsNew = false,
                PartName = field.PartDefinition.Name,
                Name = field.Name,
                DisplayName = common.DisplayName ?? field.Name,
                FieldType = field.FieldDefinition.Name,
                Required = common.Required,
                Filterable = common.Filterable,
                Hint = common.Hint,
                Placeholder = common.Placeholder,
                DefaultValue = common.DefaultValue,
                FieldTypes = fieldTypes.ToList()
            };

            switch (model.FieldType)
            {
                case nameof(TextField):
                    var text = field.GetSettings<TextFieldSettings>();
                    model.MaxLength = text.MaxLength;
                    model.Multiline = text.Multiline;
                    model.Password = text.Password;
                    break;
                case nameof(NumericField):
                    var numeric = field.GetSettings<NumericFieldSettings>();
                    model.Minimum = numeric.Minimum;
                    model.Maximum = numeric.Maximum;
                    model.Scale = numeric.Scale;
                    break;
                case nameof(EnumField):
                    model.EnumOptionsText = string.Join(Environment.NewLine, field.GetSettings<EnumFieldSettings>().Options
                        .Select(o => string.IsNullOrEmpty(o.Label) || o.Label == o.Value ? o.Value : $"{o.Value}={o.Label}"));
                    break;
                case nameof(ContentPickerField):
                    var content = field.GetSettings<ContentPickerFieldSettings>();
                    model.Multiple = content.Multiple;
                    model.PickerTarget = string.Join(",", content.DisplayedContentTypes ?? Array.Empty<string>());
                    break;
                case nameof(DictPickerField):
                    var dict = field.GetSettings<DictPickerFieldSettings>();
                    model.Multiple = dict.Multiple;
                    model.PickerTarget = dict.GroupCode;
                    break;
                case nameof(EntityPickerField):
                    var entity = field.GetSettings<EntityPickerFieldSettings>();
                    model.Multiple = entity.Multiple;
                    model.PickerTarget = entity.EntityName;
                    break;
                case nameof(TaxonomyField):
                    var tax = field.GetSettings<TaxonomyFieldSettings>();
                    model.Multiple = tax.Multiple;
                    model.PickerTarget = tax.TaxonomyCode;
                    model.MustBeLeaf = tax.MustBeLeaf;
                    break;
            }

            return model;
        }

        public static async Task DescribeAsync(
            ContentDefinitionService service,
            IContentDefinitionManager manager,
            string partName,
            string fieldName,
            ContentFieldEditModel model,
            string? description)
        {
            var part = await manager.LoadPartDefinitionAsync(partName);
            var field = part?.Fields.FirstOrDefault(f => f.Name == fieldName);
            if (field == null) return;
            var settings = ToSettings(model, field.Settings.DeepClone().AsObject());
            if (settings[nameof(ContentPartFieldSettings)] is JsonObject common)
                common["Description"] = JsonValue.Create(description ?? "");
            await service.AlterFieldAsync(partName, fieldName, settings);
        }

        public static async Task AddAsync(ContentDefinitionService service, string partName, ContentFieldEditModel model)
        {
            var fieldName = string.IsNullOrWhiteSpace(model.Name) ? model.DisplayName : model.Name;
            var field = await service.AddFieldToPartAsync(fieldName, model.DisplayName, model.FieldType, partName);
            await service.AlterFieldAsync(partName, field.Name, ToSettings(model, field.Settings.DeepClone().AsObject()));
        }

        public static JsonObject ToSettings(ContentFieldEditModel model, JsonObject? existing)
        {
            var common = existing?["ContentPartFieldSettings"] is JsonObject node
                ? ContentJson.ToObject<ContentPartFieldSettings>(node) ?? new ContentPartFieldSettings()
                : new ContentPartFieldSettings();
            common.DisplayName = model.DisplayName;
            common.Required = model.Required;
            common.Filterable = model.Filterable;
            common.Hint = model.Hint;
            common.Placeholder = model.Placeholder;
            common.DefaultValue = model.DefaultValue;

            var root = new JsonObject
            {
                [nameof(ContentPartFieldSettings)] = ContentJson.ToJsonObject(common)
            };

            switch (model.FieldType)
            {
                case nameof(TextField):
                    root[nameof(TextFieldSettings)] = ContentJson.ToJsonObject(new TextFieldSettings
                    {
                        MaxLength = model.MaxLength,
                        Multiline = model.Multiline,
                        Password = model.Password
                    });
                    break;
                case nameof(NumericField):
                    root[nameof(NumericFieldSettings)] = ContentJson.ToJsonObject(new NumericFieldSettings
                    {
                        Minimum = model.Minimum,
                        Maximum = model.Maximum,
                        Scale = model.Scale
                    });
                    break;
                case nameof(EnumField):
                    root[nameof(EnumFieldSettings)] = ContentJson.ToJsonObject(new EnumFieldSettings
                    {
                        Options = ParseOptions(model.EnumOptionsText).ToList()
                    });
                    break;
                case nameof(ContentPickerField):
                    root[nameof(ContentPickerFieldSettings)] = ContentJson.ToJsonObject(new ContentPickerFieldSettings
                    {
                        Multiple = model.Multiple,
                        DisplayedContentTypes = SplitCsv(model.PickerTarget)
                    });
                    break;
                case nameof(DictPickerField):
                    root[nameof(DictPickerFieldSettings)] = ContentJson.ToJsonObject(new DictPickerFieldSettings
                    {
                        Multiple = model.Multiple,
                        GroupCode = model.PickerTarget
                    });
                    break;
                case nameof(EntityPickerField):
                    root[nameof(EntityPickerFieldSettings)] = ContentJson.ToJsonObject(new EntityPickerFieldSettings
                    {
                        Multiple = model.Multiple,
                        EntityName = model.PickerTarget
                    });
                    break;
                case nameof(TaxonomyField):
                    root[nameof(TaxonomyFieldSettings)] = ContentJson.ToJsonObject(new TaxonomyFieldSettings
                    {
                        Multiple = model.Multiple,
                        TaxonomyCode = model.PickerTarget,
                        MustBeLeaf = model.MustBeLeaf
                    });
                    break;
            }

            return root;
        }

        public static string FieldTypeLabel(string? fieldType) => fieldType switch
        {
            nameof(TextField) => "文本",
            nameof(NumericField) => "数值",
            nameof(BooleanField) => "布尔开关",
            nameof(DateTimeField) => "日期时间",
            nameof(EnumField) => "枚举",
            _ => fieldType ?? ""
        };

        public static IEnumerable<EnumFieldOption> ParseOptions(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) yield break;
            foreach (var raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    yield return new EnumFieldOption { Value = line, Label = line };
                    continue;
                }

                var value = line[..eq].Trim();
                var label = line[(eq + 1)..].Trim();
                if (value.Length == 0) continue;
                yield return new EnumFieldOption { Value = value, Label = label.Length == 0 ? value : label };
            }
        }

        private static string[] SplitCsv(string? text)
            => string.IsNullOrWhiteSpace(text)
                ? Array.Empty<string>()
                : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}

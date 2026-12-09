using System.Collections.Generic;

namespace ACLPlugins.Core.Foundation.Content.Models
{
    /// <summary>左侧树节点。模型按分组收起；挂接在模型下面；部件库是另一份列表。</summary>
    public sealed class ContentNavNode
    {
        public string Key { get; set; } = string.Empty;
        public string? ParentKey { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public int Order { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string TypeName { get; set; } = string.Empty;
        public string PartName { get; set; } = string.Empty;
        public string AttachmentName { get; set; } = string.Empty;
        public bool IsSystem { get; set; }
        public bool IsCode { get; set; }
        public bool AlwaysVisible { get; set; }
        public string ParentCode { get; set; } = string.Empty;
    }

    public sealed class ContentGroupOption
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string? Category { get; set; }
        public string? Group { get; set; }
    }

    public sealed class TypeOverviewRow
    {
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int FieldsCount { get; set; }
        public string CategoryPath { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool Creatable { get; set; }
        public bool Listable { get; set; }
        public string Category { get; set; } = string.Empty;
        public string Group { get; set; } = string.Empty;
        /// <summary>与分组下拉的 Key 对齐，行内改目录时写这个值。</summary>
        public string GroupKey { get; set; } = string.Empty;
        public bool IsSystem { get; set; }
    }

    public sealed class ContentTypeEditModel
    {
        public bool IsNew { get; set; }
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? Category { get; set; }

        /// <summary>系统参数内部的分组。</summary>
        public string? Group { get; set; }
        public bool Creatable { get; set; } = true;
        public bool Listable { get; set; } = true;

        public List<ContentGroupOption> AvailableGroups { get; set; } = new();
        public string SelectedGroupKey { get; set; } = string.Empty;
    }

    public sealed class ContentGroupEditModel
    {
        public bool IsNew { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? ParentCode { get; set; }
        public List<ContentGroupOption> AvailableParents { get; set; } = new();
    }

    public sealed class ContentPartEditModel
    {
        public bool IsNew { get; set; }
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool Attachable { get; set; } = true;
        public bool Reusable { get; set; }
        public bool IsCode { get; set; }
    }

    public sealed class AttachPartEditModel
    {
        public string TypeName { get; set; } = string.Empty;
        public string PartName { get; set; } = string.Empty;
        public bool AsAlias { get; set; }
        public string Alias { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public List<PartPick> Parts { get; set; } = new();
    }

    public sealed class PartPick
    {
        public string Name { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool Reusable { get; set; }
    }

    public sealed class ContentFieldEditModel
    {
        public bool IsNew { get; set; }
        public string PartName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string FieldType { get; set; } = "TextField";
        public bool Required { get; set; }
        public bool Filterable { get; set; }
        public string? Hint { get; set; }
        public string? Placeholder { get; set; }
        public string? DefaultValue { get; set; }
        public int? MaxLength { get; set; }
        public bool Multiline { get; set; }
        public bool Password { get; set; }
        public decimal? Minimum { get; set; }
        public decimal? Maximum { get; set; }
        public int Scale { get; set; }
        public string EnumOptionsText { get; set; } = string.Empty;
        public bool Multiple { get; set; }
        public string? PickerTarget { get; set; }
        /// <summary>TaxonomyField：是否必须选到末级术语。</summary>
        public bool MustBeLeaf { get; set; } = true;
        public List<string> FieldTypes { get; set; } = new();
    }

    /// <summary>模型定义页一次取回的目录。分组、模型和字段的增删改仍走原来的定义服务。</summary>
    public sealed class ContentDefinitionCatalogView
    {
        public string SaveCommand { get; set; } = string.Empty;
        public int TypeCount { get; set; }
        public string SystemParamCategory { get; set; } = string.Empty;
        public List<ContentNavNode> Nodes { get; set; } = new();
        public List<TypeOverviewRow> Types { get; set; } = new();
        /// <summary>行内字段类型下拉：Value=类型名（TextField），Label=中文。</summary>
        public List<ContentFieldTypeOption> FieldTypeOptions { get; set; } = new();
        /// <summary>行内所属目录下拉（与弹窗编辑同源）。</summary>
        public List<ContentGroupOption> GroupOptions { get; set; } = new();
    }

    public sealed class ContentFieldTypeOption
    {
        public string Value { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
    }

    public sealed class FieldRow
    {
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        /// <summary>展示用中文，如「文本」。</summary>
        public string FieldType { get; set; } = string.Empty;
        /// <summary>类型名，如 TextField；行内保存用这个。</summary>
        public string FieldTypeName { get; set; } = string.Empty;
        public bool Required { get; set; }
        public string RequiredText { get; set; } = string.Empty;
        public string DefaultValue { get; set; } = string.Empty;
        public string Component { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string PartName { get; set; } = string.Empty;
        public bool IsReserved { get; set; }
    }
}

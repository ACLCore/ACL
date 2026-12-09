using System.Collections.Generic;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Content.Ui
{
    /// <summary>
    /// 一个内容类型投影给前端的编辑元数据。表单字段就是 <see cref="EntityPropertyMeta"/>，
    /// <see cref="ContentUiProperty"/> 只多带内容项 Data 里的取值路径。
    /// </summary>
    public sealed class ContentUiMeta
    {
        public string ContentType { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public bool Creatable { get; set; }
        public bool Listable { get; set; }
        public string? Description { get; set; }
        public string? Category { get; set; }
        public bool IsSystemDefined { get; set; }
        public ContentUiFormConfig UiConfig { get; set; } = new();
        /// <summary>列表页列：先标题，再按位置取可列表化的标量字段。</summary>
        public List<ContentUiProperty> ListColumns { get; set; } = new();
        public List<PageAction> Actions { get; set; } = new();
    }

    public sealed class ContentUiFormConfig
    {
        public string EntityName { get; set; } = string.Empty;
        public string DomainName { get; set; } = string.Empty;
        public int FormColumns { get; set; } = 2;
        public GroupStyle DefaultGroupStyle { get; set; } = GroupStyle.GroupBox;
        public List<ContentUiProperty> DetailProperties { get; set; } = new();
        public List<ViewGroupMeta> Groups { get; set; } = new();
    }

    /// <summary>
    /// <see cref="EntityPropertyMeta"/> 加上内容项里的路径。
    /// <see cref="EntityPropertyMeta.PropertyName"/> 是扁平键 "{Part}.{Field}"；<see cref="ValuePath"/> 是 Data 里的真实路径。
    /// 长度、范围走 <see cref="EntityPropertyMeta.ValidationRules"/>，选择器的目标写在 <see cref="EntityPropertyMeta.Selection"/>。
    /// </summary>
    public sealed class ContentUiProperty : EntityPropertyMeta
    {
        /// <summary>Data 中的取值路径，例如 ["Device","Ip","Text"] 或 ["ConnectionPart","Host"]。</summary>
        public string[] ValuePath { get; set; } = System.Array.Empty<string>();

        /// <summary>这一列可以按值筛选，行上的值在 SYS_CONTENT_VALUE。</summary>
        public bool Filterable { get; set; }

        /// <summary>占位提示文字</summary>
        public string? Placeholder { get; set; }

        /// <summary>值的 JSON 形态：string / number / boolean / datetime / array。</summary>
        public string ValueKind => Selection?.Storage=="array" ? "array" : EditorType switch
        {
            "Number" => "number",
            "Bool" => "boolean",
            "DateTime" => "datetime",
            "LookupPopup" => "array",
            "Cascader" => "array",
            _ => "string"
        };
    }

}

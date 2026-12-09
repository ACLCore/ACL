namespace ACLPlugins.Content.Settings
{
    /// <summary>类型、部件、字段都可能带的通用标记。</summary>
    public class ContentSettings
    {
        /// <summary>代码声明的定义，界面上不允许删除。</summary>
        public bool IsSystemDefined { get; set; }
    }

    /// <summary>内容类型设置。</summary>
    public class ContentTypeSettings
    {
        /// <summary>允许在界面上新建实例。单例设置类型为 false。</summary>
        public bool Creatable { get; set; }

        /// <summary>出现在内容项列表页的类型下拉里。</summary>
        public bool Listable { get; set; }

        public string? Description { get; set; }

        /// <summary>管理界面分组。系统参数字典固定为「系统参数」。</summary>
        public string? Category { get; set; }

        /// <summary>系统参数内部的分组，例如「质量」。模型管理按它再收一层。</summary>
        public string? Group { get; set; }
    }

    /// <summary>部件定义设置。</summary>
    public class ContentPartSettings
    {
        /// <summary>管理员可以手动挂到类型上。</summary>
        public bool Attachable { get; set; }

        /// <summary>同一类型上可以用不同名字挂多次。</summary>
        public bool Reusable { get; set; }

        public string? DisplayName { get; set; }
        public string? Description { get; set; }
        public string? DefaultPosition { get; set; }
    }

    /// <summary>部件挂到类型上时的设置。</summary>
    public class ContentTypePartSettings
    {
        public string? DisplayName { get; set; }
        public string? Description { get; set; }
        public string? Position { get; set; }
    }

    /// <summary>字段挂到部件上时的通用设置。字段类型专属设置另有各自的类。</summary>
    public class ContentPartFieldSettings
    {
        public string? DisplayName { get; set; }
        public string? Description { get; set; }
        public string? Position { get; set; }
        public bool Required { get; set; }

        /// <summary>
        /// 列表可以按这一列筛选、排序。单值字段写入模型索引表的一列，多值字段（各种选择器）写入 SYS_CONTENT_VALUE。
        /// 一个模型最多 <see cref="MaxFilterableSingleValueFields"/> 个可筛选的单值字段。
        /// </summary>
        public bool Filterable { get; set; }

        /// <summary>
        /// 一个模型可筛选的单值字段上限 = 模型索引表的列数上限。MySQL 一行定义长度上限 65535 字节（文本列按 1200 字节算，48 列约 57.7 KB），
        /// InnoDB 一张表最多 64 个二级索引。
        /// </summary>
        public const int MaxFilterableSingleValueFields = 48;

        public string? Hint { get; set; }
        public string? Placeholder { get; set; }
        public string? DefaultValue { get; set; }
    }

    public class TextFieldSettings
    {
        public int? MaxLength { get; set; }
        public bool Multiline { get; set; }
        public bool Password { get; set; }
    }

    public class NumericFieldSettings
    {
        public decimal? Minimum { get; set; }
        public decimal? Maximum { get; set; }
        public int Scale { get; set; }
    }

    public class EnumFieldSettings
    {
        public List<EnumFieldOption> Options { get; set; } = new();
    }

    public class EnumFieldOption
    {
        public string Value { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
    }

    public class ContentPickerFieldSettings
    {
        public string[] DisplayedContentTypes { get; set; } = Array.Empty<string>();
        public bool Multiple { get; set; }
    }

    public class DictPickerFieldSettings
    {
        public string? GroupCode { get; set; }
        public bool Multiple { get; set; }
    }

    public class EntityPickerFieldSettings
    {
        public string? EntityName { get; set; }
        public bool Multiple { get; set; }
    }

    /// <summary>分类法字段：绑定某套 Taxonomy（按编码），运行时 Cascader 选术语。</summary>
    public class TaxonomyFieldSettings
    {
        /// <summary>分类法编码（<c>Taxonomy.Code</c>），如 OrgHierarchy。</summary>
        public string? TaxonomyCode { get; set; }

        /// <summary>是否必须选到末级术语，默认 true。</summary>
        public bool MustBeLeaf { get; set; } = true;

        /// <summary>是否多选。多选时退回 Lookup 弹窗；单选走 Cascader。</summary>
        public bool Multiple { get; set; }
    }
}

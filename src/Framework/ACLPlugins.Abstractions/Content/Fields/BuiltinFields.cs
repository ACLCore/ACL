namespace ACLPlugins.Content.Fields
{
    /// <summary>单行 / 多行文本。</summary>
    public class TextField : ContentField
    {
        public string? Text { get; set; }
    }

    /// <summary>数值（整数、小数都存 decimal）。</summary>
    public class NumericField : ContentField
    {
        public decimal? Value { get; set; }
    }

    /// <summary>开关。</summary>
    public class BooleanField : ContentField
    {
        public bool Value { get; set; }
    }

    /// <summary>日期时间（UTC）。</summary>
    public class DateTimeField : ContentField
    {
        public DateTime? Value { get; set; }
    }

    /// <summary>从预定义选项里选一个，选项列表在挂接处的 <see cref="Settings.EnumFieldSettings"/>。</summary>
    public class EnumField : ContentField
    {
        public string? Value { get; set; }
    }

    /// <summary>引用其他内容项（例如页面配置里选编码规则）。存编码。</summary>
    public class ContentPickerField : ContentField
    {
        public string[] Codes { get; set; } = Array.Empty<string>();
    }

    /// <summary>引用系统参数字典。选项是该字典下的内容项，存编码。</summary>
    public class DictPickerField : ContentField
    {
        public string[] Codes { get; set; } = Array.Empty<string>();
    }

    /// <summary>引用业务实体行。雪花 Id 超出 JS 安全整数，统一按字符串存。</summary>
    public class EntityPickerField : ContentField
    {
        public string[] Ids { get; set; } = Array.Empty<string>();
    }

    /// <summary>
    /// 引用分类法术语（Taxonomy Term）。雪花 Id 按字符串存；
    /// 表单用 Cascader，挂接设置见 <see cref="Settings.TaxonomyFieldSettings"/>。
    /// </summary>
    public class TaxonomyField : ContentField
    {
        public string[] Ids { get; set; } = Array.Empty<string>();
    }
}

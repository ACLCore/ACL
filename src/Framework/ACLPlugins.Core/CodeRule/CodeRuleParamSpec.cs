using System.Collections.Generic;
using ACLPlugins.Abstractions.Extensions;

namespace ACLPlugins.Core.CodeRule
{
    /// <summary>
    /// 编码段算法向界面声明的参数项（日期格式、步长、重置周期等由算法自己提供）。
    /// 下拉选项复用 <see cref="EnumOption"/>，不要再声明一套 Label/Value。
    /// </summary>
    public class CodeRuleParamSpec
    {
        /// <summary>写入 Parameters JSON 的属性名，如 Text / Format / ResetPolicy。</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// 内置算法映射到明细行的字段，如 paramValue / startValue / step / length。
        /// 插件算法留空：参数只按 <see cref="Key"/> 存进 Parameters JSON，个数不限。
        /// </summary>
        public string RowField { get; set; } = string.Empty;

        public string Label { get; set; } = string.Empty;

        /// <summary>text | select | number</summary>
        public string Editor { get; set; } = "text";

        public string? Placeholder { get; set; }
        public string? DefaultValue { get; set; }
        public int? Min { get; set; }
        public int? Max { get; set; }
        public bool IsRequired { get; set; }

        /// <summary>
        /// 是否出现在「取值」单元格。false 表示由明细行其它列编辑（如流水 Length），仍写入 Parameters。
        /// </summary>
        public bool InValueColumn { get; set; } = true;

        public List<EnumOption>? Options { get; set; }

        /// <summary>
        /// 条件字段（默认 provider）。与 <see cref="VisibleWhenValues"/> 一起控制页面配置表单是否显示本项。
        /// </summary>
        public string? VisibleWhenField { get; set; }

        /// <summary>该字段等于其中任一值时显示；空则始终显示。</summary>
        public string[]? VisibleWhenValues { get; set; }
    }
}

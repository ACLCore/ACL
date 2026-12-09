using System.Collections.Generic;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.PageConfig
{
    /// <summary>
    /// 页面业务配置项定义元数据
    /// </summary>
    public class PageConfigDefinition
    {
        /// <summary>与 <c>UsePageConfig</c> 声明的页面标识对齐。</summary>
        public string PageCode { get; set; } = string.Empty;
        public string ConfigKey { get; set; } = string.Empty;
        public string ConfigName { get; set; } = string.Empty;
        public string ConfigType { get; set; } = string.Empty; // NumberRule, Enable, PrintTemplate, Custom
        public string? DefaultValue { get; set; }
        public string? Description { get; set; }

        /// <summary>
        /// NumberRule 配置项写入的实体属性名（如 "No", "OrderNo", "BillNo"）。
        /// 由 RegisterNumberRule 的 Lambda 提取。未声明则不发号。
        /// </summary>
        public string? TargetProperty { get; set; }

        /// <summary>
        /// Custom 配置的表单字段元数据（复用 <see cref="CodeRuleParamSpec"/>，
        /// 抽屉经 EntityFormBody / FormItemRenderer 渲染）。
        /// </summary>
        public List<CodeRuleParamSpec>? FieldSpecs { get; set; }
    }
}

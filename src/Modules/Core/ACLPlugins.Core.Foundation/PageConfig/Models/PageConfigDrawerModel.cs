using System.Collections.Generic;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.PageConfig.Models
{
    /// <summary>
    /// 前端派发 PageConfigDrawer 命令的载荷参数
    /// </summary>
    public class PageConfigPayload
    {
        public string? Action { get; set; }
        public string? PageCode { get; set; }
        public string? ViewCode { get; set; }
        public string? EntityName { get; set; }
        public string? DomainName { get; set; }
        public string? OrgId { get; set; }
        public List<PageConfigDrawerItemModel>? Items { get; set; }
    }

    /// <summary>
    /// 可选编码规则项 DTO（雪花 ID 用字符串传递，避免前端 JS 精度丢失）
    /// </summary>
    public class CodeRuleOptionDto
    {
        public string Id { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string DisplayText => $"{Code} - {Name}";
    }

    /// <summary>
    /// 可选打印模板项 DTO（雪花ID严格以字符串形式承载）
    /// </summary>
    public class PrintTemplateOptionDto
    {
        public string Id { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Engine { get; set; } = string.Empty;
        public string DisplayText => string.IsNullOrWhiteSpace(Engine) ? $"{Code} - {Name}" : $"{Code} - {Name} ({Engine})";
    }

    /// <summary>
    /// 抽屉内单条配置项视图模型
    /// </summary>
    public class PageConfigDrawerItemModel
    {
        public string Id { get; set; } = string.Empty;
        public string ConfigKey { get; set; } = string.Empty;
        public string ConfigName { get; set; } = string.Empty;
        public string ConfigType { get; set; } = string.Empty; // NumberRule, Enable, PrintTemplate, Custom
        public string? ConfigValue { get; set; }
        public string? DefaultValue { get; set; }
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;

        /// <summary>Custom 项的表单字段元数据（驱动 EntityFormBody）。</summary>
        public List<CodeRuleParamSpec>? FieldSpecs { get; set; }

        /// <summary>
        /// 功能启用开关专用布尔属性双向绑定
        /// </summary>
        public bool BoolValue
        {
            get
            {
                var val = !string.IsNullOrWhiteSpace(ConfigValue) ? ConfigValue : DefaultValue;
                if (bool.TryParse(val, out var b)) return b;
                return val is "1" or "yes" or "YES" or "true" or "True";
            }
            set
            {
                ConfigValue = value ? "true" : "false";
            }
        }

        /// <summary>
        /// 流水号规则下拉选择器选中的规则标识（Id 或 Code 字符串）
        /// </summary>
        public string SelectedRuleIdOrCode
        {
            get => ConfigValue ?? DefaultValue ?? string.Empty;
            set => ConfigValue = value;
        }
    }

    /// <summary>
    /// 就地页面配置抽屉组件模型
    /// </summary>
    public class PageConfigDrawerModel
    {
        public string PageCode { get; set; } = string.Empty;
        public string? ViewCode { get; set; }
        public string? PageTitle { get; set; }
        public string? OrgId { get; set; }
        public List<CodeRuleOptionDto> AvailableCodeRules { get; set; } = new();
        public List<PrintTemplateOptionDto> AvailablePrintTemplates { get; set; } = new();
        public List<PageConfigDrawerItemModel> Items { get; set; } = new();
    }
}

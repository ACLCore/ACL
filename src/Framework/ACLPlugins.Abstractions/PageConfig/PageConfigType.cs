using System.ComponentModel.DataAnnotations;

namespace ACLPlugins.Abstractions.PageConfig
{
    /// <summary>
    /// 页面业务配置类型标准枚举
    /// </summary>
    public enum PageConfigType
    {
        /// <summary>
        /// 业务开关（布尔控制）
        /// </summary>
        [Display(Name = "业务开关")]
        Enable = 0,

        /// <summary>
        /// 单号规则（绑定编码规则生成唯一单据流水）
        /// </summary>
        [Display(Name = "单号规则")]
        NumberRule = 1,

        /// <summary>
        /// 打印模板（绑定打印格式与模板定义）
        /// </summary>
        [Display(Name = "打印模板")]
        PrintTemplate = 2,

        /// <summary>
        /// 自定义配置（通用键值或复合 JSON）
        /// </summary>
        [Display(Name = "自定义配置")]
        Custom = 3
    }
}

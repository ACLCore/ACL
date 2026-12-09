using System.ComponentModel.DataAnnotations;
using ACLPlugins.Content;

namespace ACLPlugins.Core.Foundation.SystemSettings.Models
{
    /// <summary>
    /// 系统基础设置节：产品名称、LOGO、默认语言/日期格式、版权与备案。
    /// 全局单例，经 <c>ISiteSettingsService.GetAsync&lt;GeneralSiteSettings&gt;</c> 读写；公司名称为部署单位信息；组织授权在组织管理中维护。
    /// </summary>
    public sealed class GeneralSiteSettings : ContentPart
    {
        public const string DefaultSystemNameValue = "ACL 协同制造运营平台";
        public const string DefaultSystemShortNameValue = "ACL MES";
        public const string DefaultLanguageValue = "zh-CN";
        public const string DefaultDateFormatValue = "yyyy-MM-dd HH:mm:ss";

        [Display(Name = "公司/单位名称", Description = "使用本系统的公司或单位名称")]
        [MaxLength(200)]
        public string CompanyName { get; set; } = string.Empty;

        [Display(Name = "系统全称", Description = "登录页与浏览器标题等处的产品全称")]
        [MaxLength(100)]
        public string SystemName { get; set; } = DefaultSystemNameValue;

        [Display(Name = "系统简称", Description = "侧栏与窄屏展示用的短名称")]
        [MaxLength(40)]
        public string SystemShortName { get; set; } = DefaultSystemShortNameValue;

        [Display(Name = "默认语言", Description = "界面默认语言，如 zh-CN")]
        [MaxLength(20)]
        public string DefaultLanguage { get; set; } = DefaultLanguageValue;

        [Display(Name = "日期时间格式", Description = "列表与表单默认日期时间格式")]
        [MaxLength(40)]
        public string DateFormat { get; set; } = DefaultDateFormatValue;
    }
}

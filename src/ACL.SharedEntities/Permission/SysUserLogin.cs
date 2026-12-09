using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 用户第三方与多认证方式登录映射表。
    /// 支撑多登录插件（企业微信扫码、钉钉扫码、飞书、短信、OAuth2、OpenID Connect）。
    /// </summary>
    [Table("SYS_USER_LOGIN")]
    [Display(Name = "第三方登录映射", Description = "记录用户与外部登录提供者的关联凭据")]
    public partial class SysUserLogin : BaseEntity
    {
        /// <summary>
        /// 关联系统内部用户 ID
        /// </summary>
        [ParentId]
        [Display(Name = "用户 ID")]
        public partial long UserId { get; set; }

        public partial SysUser? User { get; set; }

        /// <summary>
        /// 登录提供商标识（如 Password, WeChatWork, DingTalk, Feishu, OAuth2, Sms）
        /// </summary>
        [ManagedProperty(DefaultValue = "Password")]
        [MaxLength(50)]
        [Display(Name = "登录提供商")]
        public partial string LoginProvider { get; set; }

        /// <summary>
        /// 外部提供商唯一身份标识（如 微信 OpenId / UnionId、钉钉 UserId、手机号、OAuth sub）
        /// </summary>
        [ManagedProperty(DefaultValue = "")]
        [MaxLength(128)]
        [Display(Name = "外部凭证标识")]
        public partial string ProviderKey { get; set; }

        /// <summary>
        /// 登录方式显示名称（如 "企业微信扫码", "钉钉办公"）
        /// </summary>
        [MaxLength(100)]
        [Display(Name = "显示名称")]
        public partial string? ProviderDisplayName { get; set; }
    }
}

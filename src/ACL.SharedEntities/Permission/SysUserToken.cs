using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 用户安全令牌与两步验证凭据表。
    /// 支撑 2FA Authenticator Key、短信重置凭证与紧急恢复码。
    /// </summary>
    [Table("SYS_USER_TOKEN")]
    [Display(Name = "用户安全令牌", Description = "记录用户 2FA 密钥、重置密码时效凭据等")]
    public partial class SysUserToken : BaseEntity
    {
        /// <summary>
        /// 关联系统内部用户 ID
        /// </summary>
        [ParentId]
        [Display(Name = "用户 ID")]
        public partial long UserId { get; set; }

        public partial SysUser? User { get; set; }

        /// <summary>
        /// 令牌提供方（如 TwoFactor, ResetPassword, EmailConfirmation）
        /// </summary>
        [ManagedProperty(DefaultValue = "TwoFactor")]
        [MaxLength(50)]
        [Display(Name = "提供方")]
        public partial string LoginProvider { get; set; }

        /// <summary>
        /// 令牌名称（如 AuthenticatorKey, RecoveryCodes）
        /// </summary>
        [ManagedProperty(DefaultValue = "")]
        [MaxLength(50)]
        [Display(Name = "令牌名称")]
        public partial string Name { get; set; }

        /// <summary>
        /// 令牌内容（加密存储的密钥、验证码或恢复码列表）
        /// </summary>
        [MaxLength(2000)]
        [Display(Name = "令牌内容")]
        public partial string? Value { get; set; }

        /// <summary>
        /// 令牌过期时间
        /// </summary>
        [Display(Name = "过期时间")]
        public partial DateTime? ExpireTime { get; set; }

        /// <summary>
        /// 刷新会话的当前组织编码（仅刷新令牌行使用）：登录时写入、切组织时更新，刷新时恢复并重新校验成员资格。
        /// </summary>
        [MaxLength(50)]
        [Display(Name = "会话组织")]
        public partial string? OrgId { get; set; }

        /// <summary>刷新会话的当前组织节点。空表示不收窄。仅刷新令牌行使用。</summary>
        [MaxLength(32)]
        [Display(Name = "会话节点")]
        public partial string? NodeCode { get; set; }

        /// <summary>会话节点的组织类型编码。仅刷新令牌行使用。</summary>
        [MaxLength(50)]
        [Display(Name = "会话节点类型")]
        public partial string? NodeType { get; set; }

        /// <summary>
        /// 签发刷新会话时用户的安全戳（仅刷新令牌行使用）。改密、强制下线轮换安全戳后，与用户当前安全戳不一致的会话一律作废。
        /// </summary>
        [MaxLength(64)]
        [Display(Name = "会话安全戳")]
        public partial string? SecurityStamp { get; set; }
}
}

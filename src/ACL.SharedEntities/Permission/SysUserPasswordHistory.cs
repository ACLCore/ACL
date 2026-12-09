using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 用户历史密码哈希。改密时把旧哈希追加进来，用于“不能和最近 N 次相同”的校验。
    /// </summary>
    [Table("SYS_USER_PWD_HISTORY")]
    [Display(Name = "历史密码")]
    public partial class SysUserPasswordHistory : BaseEntity
    {
        [Display(Name = "用户 ID")]
        public partial long UserId { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(200)]
        [Display(Name = "密码哈希")]
        public partial string PasswordHash { get; set; }

        /// <summary>这条密码被替换下来的时间（UTC）。</summary>
        [Display(Name = "替换时间")]
        public partial DateTime RetiredAt { get; set; }
    }
}

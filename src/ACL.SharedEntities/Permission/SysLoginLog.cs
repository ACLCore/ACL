using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 登录日志（只追加）。每次登录尝试一行，成功失败都记；只由认证服务写入，页面只读。
    /// </summary>
    [Table("SYS_LOGIN_LOG")]
    [Display(Name = "登录日志")]
    [BusinessRules(typeof(SysLoginLogRules))]
    public partial class SysLoginLog : BaseEntity
    {
        /// <summary>匹配到的系统用户 Id；账号不存在时为空。</summary>
        [Display(Name = "用户 ID")]
        public partial long? UserId { get; set; }

        /// <summary>登录框里输入的账号（AD 登录时为域账号）。</summary>
        [ManagedProperty(DefaultValue = "")]
        [MaxLength(128)]
        [Display(Name = "登录账号")]
        public partial string UserCode { get; set; }

        [MaxLength(100)]
        [Display(Name = "用户名称")]
        public partial string? UserName { get; set; }

        /// <summary>登录时间（UTC）。</summary>
        [Display(Name = "登录时间")]
        public partial DateTime LoginTime { get; set; }

        [MaxLength(64)]
        [Display(Name = "IP")]
        public partial string? ClientIp { get; set; }

        [MaxLength(512)]
        [Display(Name = "客户端")]
        public partial string? UserAgent { get; set; }

        /// <summary>登录提供方：Local 或外部提供方名称（如 AD），取自登录事件。</summary>
        [ManagedProperty(DefaultValue = "Local")]
        [MaxLength(32)]
        [Display(Name = "来源")]
        public partial string Provider { get; set; }

        [Display(Name = "是否成功")]
        public partial bool IsSuccess { get; set; }

        [MaxLength(64)]
        [Display(Name = "失败代码")]
        public partial string? FailCode { get; set; }

        [MaxLength(500)]
        [Display(Name = "失败原因")]
        public partial string? FailReason { get; set; }
    }

    public static class SysLoginLogRules
    {
        public static Task OnSavingAsync(SysLoginLog entity, DataAction action, IServiceProvider sp)
        {
            ACLPlugins.Data.ReadOnlyTable.GuardSystemMaintained(action, "登录日志只能由系统追加");
            return Task.CompletedTask;
        }
    }
}

using System;
using System.ComponentModel.DataAnnotations;
using ACLPlugins.Content;

namespace ACLPlugins.Core.Users.Services.Security
{
    /// <summary>
    /// 登录安全的内容设置节。运行时从 <c>ISiteSettingsService.GetAsync&lt;PasswordPolicySettings&gt;</c> 读，
    /// 全局作用域。属性初始值与 <see cref="PasswordPolicy.Default"/> 一致。
    /// </summary>
    public sealed class PasswordPolicySettings : ContentPart
    {
        [Display(Name = "密码最小长度", Description = "新密码至少多少位")]
        [Range(1, 128)]
        public int MinLength { get; set; } = 6;

        [Display(Name = "须含大写字母")]
        public bool RequireUpper { get; set; }

        [Display(Name = "须含小写字母")]
        public bool RequireLower { get; set; }

        [Display(Name = "须含数字")]
        public bool RequireDigit { get; set; }

        [Display(Name = "须含特殊字符")]
        public bool RequireSymbol { get; set; }

        [Display(Name = "密码有效天数", Description = "0 表示不过期；只对本地密码生效")]
        [Range(0, 3650)]
        public int ExpireDays { get; set; }

        [Display(Name = "不能重复最近几次密码", Description = "含当前密码；0 表示不限制")]
        [Range(0, 24)]
        public int HistoryCount { get; set; }

        [Display(Name = "连续失败锁定次数")]
        [Range(1, 100)]
        public int LockoutMaxFailedAttempts { get; set; } = 5;

        [Display(Name = "锁定分钟数")]
        [Range(1, 1440)]
        public int LockoutMinutes { get; set; } = 5;

        public PasswordPolicy ToPolicy()
        {
            var defaults = PasswordPolicy.Default;
            return new PasswordPolicy
            {
                MinLength = Math.Max(1, MinLength <= 0 ? defaults.MinLength : MinLength),
                RequireUpper = RequireUpper,
                RequireLower = RequireLower,
                RequireDigit = RequireDigit,
                RequireSymbol = RequireSymbol,
                ExpireDays = Math.Max(0, ExpireDays),
                HistoryCount = Math.Max(0, HistoryCount),
                LockoutMaxFailedAttempts = Math.Max(1, LockoutMaxFailedAttempts <= 0 ? defaults.LockoutMaxFailedAttempts : LockoutMaxFailedAttempts),
                LockoutMinutes = Math.Max(1, LockoutMinutes <= 0 ? defaults.LockoutMinutes : LockoutMinutes)
            };
        }
    }
}

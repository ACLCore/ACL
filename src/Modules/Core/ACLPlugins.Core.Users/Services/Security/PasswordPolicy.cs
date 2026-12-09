using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Content.Settings;

namespace ACLPlugins.Core.Users.Services.Security
{
    /// <summary>
    /// 密码与锁定策略。
    /// 运行时从站点设置 <see cref="PasswordPolicySettings"/> 读出（<see cref="SiteSettingsPasswordPolicyProvider"/>）。
    /// 新建用户、改密码、重置密码、登录都用这一个对象。
    /// 默认：最少 6 位、无复杂度、不过期、失败 5 次锁 5 分钟。
    /// </summary>
    public sealed class PasswordPolicy
    {
        public int MinLength { get; init; } = 6;
        public bool RequireUpper { get; init; }
        public bool RequireLower { get; init; }
        public bool RequireDigit { get; init; }
        public bool RequireSymbol { get; init; }
        /// <summary>密码有效天数，0 表示不过期。只对本地密码生效。</summary>
        public int ExpireDays { get; init; }
        /// <summary>新密码不能与最近 N 个密码相同（含当前密码），0 表示不限制。</summary>
        public int HistoryCount { get; init; }

        public int LockoutMaxFailedAttempts { get; init; } = 5;
        public int LockoutMinutes { get; init; } = 5;

        public static PasswordPolicy Default { get; } = new();

        private static readonly Assembly OwnerAssembly = typeof(PasswordPolicy).Assembly;

        private enum MissingRequirement
        {
            MinLength,
            Upper,
            Lower,
            Digit,
            Symbol
        }

        private List<MissingRequirement> CollectMissing(string? password)
        {
            password ??= string.Empty;
            var missing = new List<MissingRequirement>(5);
            if (password.Length < MinLength) missing.Add(MissingRequirement.MinLength);
            if (RequireUpper && !password.Any(char.IsUpper)) missing.Add(MissingRequirement.Upper);
            if (RequireLower && !password.Any(char.IsLower)) missing.Add(MissingRequirement.Lower);
            if (RequireDigit && !password.Any(char.IsDigit)) missing.Add(MissingRequirement.Digit);
            if (RequireSymbol && password.All(char.IsLetterOrDigit)) missing.Add(MissingRequirement.Symbol);
            return missing;
        }

        private string FormatDefault(List<MissingRequirement> missing)
        {
            var items = missing.Select(m => m switch
            {
                MissingRequirement.MinLength => $"至少 {MinLength} 位",
                MissingRequirement.Upper => "大写字母",
                MissingRequirement.Lower => "小写字母",
                MissingRequirement.Digit => "数字",
                MissingRequirement.Symbol => "特殊字符",
                _ => string.Empty
            });
            return "密码不符合安全策略：需要" + string.Join("、", items);
        }

        /// <summary>复杂度校验（返回规范中文原文，供启动校验与服务端日志使用）。返回 null 表示通过。</summary>
        public string? Validate(string? password)
        {
            var missing = CollectMissing(password);
            return missing.Count == 0 ? null : FormatDefault(missing);
        }

        /// <summary>复杂度校验（按当前界面语言本地化，供面向用户的接口响应使用）。返回 null 表示通过。</summary>
        public string? ValidateLocalized(string? password)
        {
            var missing = CollectMissing(password);
            if (missing.Count == 0) return null;

            const string summaryTemplate = "密码不符合安全策略：需要{0}";
            if (string.Equals(CultureInfo.CurrentUICulture.Name, UiText.DefaultCulture, StringComparison.OrdinalIgnoreCase)
                || string.Equals(UiText.T(OwnerAssembly, summaryTemplate), summaryTemplate, StringComparison.Ordinal))
            {
                return FormatDefault(missing);
            }

            var items = missing.Select(m => m switch
            {
                MissingRequirement.MinLength => UiText.T(OwnerAssembly, "密码长度至少 {0} 位", MinLength),
                MissingRequirement.Upper => UiText.T(OwnerAssembly, "包含大写字母"),
                MissingRequirement.Lower => UiText.T(OwnerAssembly, "包含小写字母"),
                MissingRequirement.Digit => UiText.T(OwnerAssembly, "包含数字"),
                MissingRequirement.Symbol => UiText.T(OwnerAssembly, "包含特殊字符"),
                _ => string.Empty
            });
            return UiText.T(OwnerAssembly, summaryTemplate, string.Join(", ", items));
        }

        /// <summary>复杂度校验并构造面向用户的 <see cref="InvalidRequestException"/>：单项缺失走模板重载以保留中文异常日志。</summary>
        public InvalidRequestException? ValidateAsException(string? password)
        {
            var missing = CollectMissing(password);
            if (missing.Count == 0) return null;

            if (missing.Count == 1)
            {
                return missing[0] switch
                {
                    MissingRequirement.MinLength => new InvalidRequestException("密码不符合安全策略：需要至少 {0} 位", MinLength),
                    MissingRequirement.Upper => new InvalidRequestException("密码不符合安全策略：需要包含大写字母"),
                    MissingRequirement.Lower => new InvalidRequestException("密码不符合安全策略：需要包含小写字母"),
                    MissingRequirement.Digit => new InvalidRequestException("密码不符合安全策略：需要包含数字"),
                    MissingRequirement.Symbol => new InvalidRequestException("密码不符合安全策略：需要包含特殊字符"),
                    _ => new InvalidRequestException(FormatDefault(missing))
                };
            }

            return new InvalidRequestException(ValidateLocalized(password)!);
        }

        public bool IsExpired(SysUser user, DateTime utcNow)
        {
            if (ExpireDays <= 0) return false;
            var since = user.PasswordChangedAt ?? user.CreatedAt;
            return utcNow > since.AddDays(ExpireDays);
        }
    }

    public interface IPasswordPolicyProvider
    {
        Task<PasswordPolicy> GetAsync();
    }

    /// <summary>固定策略，测试用。</summary>
    public sealed class StaticPasswordPolicyProvider : IPasswordPolicyProvider
    {
        private readonly PasswordPolicy _policy;
        public StaticPasswordPolicyProvider(PasswordPolicy? policy = null) => _policy = policy ?? PasswordPolicy.Default;
        public Task<PasswordPolicy> GetAsync() => Task.FromResult(_policy);
    }

    /// <summary>从全局站点设置读密码策略。设置节还没有时按默认策略。</summary>
    public sealed class SiteSettingsPasswordPolicyProvider : IPasswordPolicyProvider
    {
        private readonly ISiteSettingsService _settings;

        public SiteSettingsPasswordPolicyProvider(ISiteSettingsService settings) => _settings = settings;

        public async Task<PasswordPolicy> GetAsync()
        {
            try
            {
                return (await _settings.GetAsync<PasswordPolicySettings>()).ToPolicy();
            }
            catch
            {
                return PasswordPolicy.Default;
            }
        }
    }
}

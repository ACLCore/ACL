namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// 全局登录与安全认证策略开关配置。
    /// 保存在系统状态文档中，支持动态配置与热加载。
    /// </summary>
    public class LoginSettings
    {
        /// <summary>
        /// 是否允许账号密码登录
        /// </summary>
        public bool AllowPasswordLogin { get; set; } = true;

        /// <summary>
        /// 是否允许第三方 / 外部扩展登录（企业微信、钉钉等）
        /// </summary>
        public bool AllowExternalLogin { get; set; } = true;

        /// <summary>
        /// 是否开启账号强制有效期到期拦截
        /// </summary>
        public bool EnableUserExpiration { get; set; } = true;

        /// <summary>
        /// 是否开启 SecurityStamp 安全戳实时阻断与踢下线
        /// </summary>
        public bool ValidateSecurityStamp { get; set; } = true;

        /// <summary>
        /// 是否开启防暴力破解连续输错密码锁定
        /// </summary>
        public bool EnableLockout { get; set; } = true;

        /// <summary>
        /// 连续登录失败最大尝试次数
        /// </summary>
        public int MaxFailedAccessAttempts { get; set; } = 5;

        /// <summary>
        /// 触发锁定后的冷却时长（分钟）
        /// </summary>
        public int LockoutDurationMinutes { get; set; } = 5;
    }
}

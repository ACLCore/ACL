using System;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// JWT 校验与签发共用的缺省配置。内核只做 Bearer 校验；签发由用户插件通过 <see cref="IJwtTokenService"/> 调用。
    /// </summary>
    public static class JwtAuthDefaults
    {
        public const string Issuer = "ACLPlugins.Host";
        public const string Audience = "ACLPlugins.Client";

        public const string OrgIdClaim = "OrgId";
        public const string EnterpriseIdClaim = "EnterpriseId";
        public const string NodeCodeClaim = "NodeCode";
        public const string NodeTypeClaim = "NodeType";

        /// <summary>与前端 localStorage 键名一致；HttpOnly Cookie 供 Blazor / JwtBearer 读取。</summary>
        public const string AccessTokenCookieName = KnownStorageKeys.AccessToken;

        public const string SecretKeyPath = "Jwt:SecretKey";

        /// <summary>HS256 的密钥长度下限。短于此值时 JWT 库会在首次签发时抛难懂的异常。</summary>
        private const int MinimumSecretBytes = 32;

        /// <summary>
        /// 读取签名密钥。密钥不设默认值、也不在启动时随机生成：
        /// 写成常量会随每个插件 DLL 一起分发，随机生成则多实例部署时各节点签发的 Token 互不认。
        /// 由部署方通过环境变量 Jwt__SecretKey、user-secrets 或 appsettings.Development.json 提供，各节点取值必须一致。
        /// </summary>
        public static string ResolveSecretKey(IConfiguration? configuration)
        {
            var key = configuration?[SecretKeyPath]?.Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new InvalidOperationException(
                    $"缺少配置 {SecretKeyPath}，请设置一个至少 {MinimumSecretBytes} 字节的随机值"
                    + "（环境变量 Jwt__SecretKey、dotnet user-secrets 或 appsettings.Development.json）。");
            }

            if (Encoding.UTF8.GetByteCount(key) < MinimumSecretBytes)
            {
                throw new InvalidOperationException($"{SecretKeyPath} 至少需要 {MinimumSecretBytes} 字节。");
            }

            return key;
        }
    }
}

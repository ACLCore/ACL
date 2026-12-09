using System;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// 会话凭证（访问令牌、刷新会话、切组织）上的安全戳与用户当前安全戳比对的唯一规则，所有入口共用：
    /// 两边都必须非空且完全一致。用户没有安全戳、凭证没带安全戳，一律拒绝，没有入口例外
    /// （登录时会为没有安全戳的老用户补一个，见 AuthenticationService）。
    /// </summary>
    public static class SecurityStampRule
    {
        public static bool Matches(string? userStamp, string? credentialStamp) =>
            !string.IsNullOrEmpty(userStamp)
            && !string.IsNullOrEmpty(credentialStamp)
            && string.Equals(userStamp, credentialStamp, StringComparison.Ordinal);
    }
}

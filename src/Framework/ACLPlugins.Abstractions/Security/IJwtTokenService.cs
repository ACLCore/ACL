using System.Collections.Generic;
using System.Security.Claims;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// JWT 签发与解析。内核负责 Bearer 校验管道；用户插件负责登录后签发。
    /// </summary>
    public interface IJwtTokenService
    {
        /// <param name="currentOrgId">当前会话组织；不写入用户主档。</param>
        /// <param name="currentEnterpriseId">当前会话企业；不写入用户主档。</param>
        /// <param name="nodeCode">当前组织节点；不写入用户主档。空表示不收窄。</param>
        /// <param name="nodeType">节点类型编码。</param>
        string GenerateToken(IUser user, IEnumerable<string>? roles = null, string? currentOrgId = null, string? currentEnterpriseId = null, string? nodeCode = null, string? nodeType = null);

        ClaimsPrincipal? ValidateToken(string token);
    }
}

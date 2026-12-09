using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 当前登录用户：身份、会话组织、权限校验。
    /// </summary>
    public interface ICurrentUserService
    {
        /// <summary>当前登录用户 ID。</summary>
        string UserId { get; }

        /// <summary>当前登录用户名。</summary>
        string UserName { get; }

        /// <summary>是否为系统管理员。</summary>
        bool IsAdmin { get; }

        /// <summary>当前会话组织，来自 JWT OrgId，不是部门。最长 32 位。</summary>
        string? OrgId { get; }

        /// <summary>当前会话企业，来自 JWT EnterpriseId。没有该声明时为 null，查询不加企业条件。</summary>
        string? EnterpriseId => null;

        /// <summary>当前组织节点编码，来自 JWT。没有选择节点时为 null。</summary>
        string? NodeCode => null;

        /// <summary>当前组织节点类型编码，来自 JWT。没有选择节点时为 null。</summary>
        string? NodeType => null;

        /// <summary>是否拥有指定权限码。</summary>
        Task<bool> HasPermissionAsync(string permissionCode);

        /// <summary>全局管理员：用户本身是管理员，或任一有效角色是管理员角色。默认只看 <see cref="IsAdmin"/>。</summary>
        Task<bool> IsUnrestrictedAsync() => Task.FromResult(IsAdmin);

        /// <summary>当前用户已授予的权限码集合。</summary>
        Task<HashSet<string>> GetGrantedPermissionsAsync();

        /// <summary>授权变更后清除权限缓存。</summary>
        void InvalidatePermissions(string? userId = null);
    }
}

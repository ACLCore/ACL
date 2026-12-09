using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 角色权限分配。
    /// 鉴权由 API 中间件 / CommandDispatcher 负责，本服务不做二次 RBAC。
    /// </summary>
    public interface IRolePermissionAppService
    {
        Task<IReadOnlyList<PermissionCatalogNode>> GetPermissionTreeAsync(CancellationToken cancellationToken = default);

        Task<IReadOnlyList<string>> GetRoleGrantsAsync(long roleId, CancellationToken cancellationToken = default);

        /// <summary>增量 Diff 保存角色权限，返回最终授权项数量。</summary>
        Task<int> SaveRoleGrantsAsync(long roleId, IEnumerable<string> permissionCodes, CancellationToken cancellationToken = default);
    }
}

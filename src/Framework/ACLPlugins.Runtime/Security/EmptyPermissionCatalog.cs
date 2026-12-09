using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Security;

namespace ACLPlugins.Runtime.Security
{
    /// <summary>
    /// 无 Foundation 插件时的失败关闭目录：授权树为空。
    /// </summary>
    public sealed class EmptyPermissionCatalog : IPermissionCatalog
    {
        public Task<IReadOnlyList<PermissionCatalogNode>> GetTreeAsync()
            => Task.FromResult<IReadOnlyList<PermissionCatalogNode>>(Array.Empty<PermissionCatalogNode>());
    }
}

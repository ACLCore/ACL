using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 无授权插件时的失败关闭实现：任何权限校验均为 false。
    /// </summary>
    public sealed class DenyAllCurrentUserService : ICurrentUserService
    {
        public string UserId => string.Empty;
        public string UserName => string.Empty;
        public bool IsAdmin => false;
        public string? OrgId => null;

        public Task<bool> HasPermissionAsync(string permissionCode) => Task.FromResult(false);

        public Task<HashSet<string>> GetGrantedPermissionsAsync()
            => Task.FromResult(new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        public void InvalidatePermissions(string? userId = null)
        {
        }
    }
}

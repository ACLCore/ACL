using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 登录态里放的是 UserCode（历史会话也可能是数字 Id），统一解析成 <see cref="SysUser.Id"/>。
    /// 组织管理范围与用户组组主判定共用一套解析，避免两处写法漂移。
    /// </summary>
    public static class RbacCurrentUser
    {
        /// <summary>解析不出来（未登录、账号已删）时返回 0，调用方按「谁都不是」处理。</summary>
        public static async Task<long> ResolveIdAsync(ISqlSugarClient db, ICurrentUserService? currentUser)
        {
            var key = currentUser?.UserId;
            if (string.IsNullOrEmpty(key)) return 0;

            var isNumeric = long.TryParse(key, out var parsed);
            var ids = await db.Queryable<SysUser>()
                .Where(u => u.UserCode == key || (isNumeric && u.Id == parsed))
                .Select(u => u.Id)
                .ToListAsync();

            return ids.Count == 0 ? 0 : (isNumeric && ids.Contains(parsed) ? parsed : ids[0]);
        }
    }
}

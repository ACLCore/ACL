using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 组织成员关系变了：刷新受影响用户的 SecurityStamp（旧登录凭证失效，等于踢下线），并清权限缓存。
    /// </summary>
    internal static class OrgSessionKicker
    {
        /// <remarks>有 <see cref="IUserService"/> 时复用它的 RefreshSecurityStampAsync（同时通知强制下线的处理器）。</remarks>
        public static async Task KickUsersAsync(ISqlSugarClient db, IPermissionCacheInvalidator cache, IEnumerable<long> userIds, IUserService? users = null)
        {
            var ids = userIds.Where(i => i > 0).Distinct().ToList();
            if (ids.Count == 0) return;
            if (users != null)
            {
                var codes = await db.Queryable<SysUser>().Where(u => ids.Contains(u.Id)).Select(u => u.UserCode).ToListAsync();
                foreach (var code in codes)
                    await users.RefreshSecurityStampAsync(code);
                await cache.InvalidateUsersAsync(ids);
                return;
            }
            foreach (var id in ids)
            {
                // 在 C# 里先算好：表达式里的 Guid.NewGuid().ToString("N") 各库翻译不一
                // （SQL Server 译成非法的 FORMAT(uniqueidentifier)，PostgreSQL 要扩展，MySQL/Oracle/SQLite 译错）。
                var stamp = Guid.NewGuid().ToString("N");
                await db.Updateable<SysUser>()
                    .SetColumns(u => u.SecurityStamp == stamp)
                    .Where(u => u.Id == id)
                    .ExecuteCommandAsync();
            }
            await cache.InvalidateUsersAsync(ids);
        }

        /// <summary>组织及其下级的全部成员。</summary>
        public static async Task<List<long>> MembersOfSubtreeAsync(ISqlSugarClient db, string orgCode)
        {
            var codes = await SysOrgTreeRules.DescendantCodesAsync(db, new[] { orgCode });
            return await db.Queryable<SysUserOrg>()
                .Where(l => codes.Contains(l.OrgId) && l.IsDeleted == false)
                .Select(l => l.UserId)
                .Distinct()
                .ToListAsync();
        }
    }
}

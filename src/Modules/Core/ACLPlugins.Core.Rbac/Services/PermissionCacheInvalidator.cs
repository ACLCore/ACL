using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 授权变更后失效受影响用户的权限缓存。缓存按会话 UserId 建键，可能是账号也可能是数字 Id，两种都清。
    /// 查不出受影响用户时清空全部缓存（宁可多清，不留旧权限）。
    /// 只作用于本进程；多实例部署时其它节点仍按缓存时长过期。
    /// </summary>
    public interface IPermissionCacheInvalidator
    {
        Task InvalidateUsersAsync(IEnumerable<long> userIds);

        Task InvalidateGroupMembersAsync(long groupId);

        void InvalidateAll();
    }

    public sealed class PermissionCacheInvalidator : IPermissionCacheInvalidator
    {
        private readonly ISqlSugarClient _db;

        public PermissionCacheInvalidator(ISqlSugarClient db)
        {
            _db = db;
        }

        public async Task InvalidateUsersAsync(IEnumerable<long> userIds)
        {
            var ids = userIds.Where(id => id != 0).Distinct().ToList();
            if (ids.Count == 0) return;

            try
            {
                var codes = await _db.Queryable<SysUser>()
                    .Where(u => ids.Contains(u.Id))
                    .Select(u => u.UserCode)
                    .ToListAsync();

                foreach (var id in ids)
                {
                    CurrentUserService.InvalidateCache(id.ToString());
                }
                foreach (var code in codes.Where(c => !string.IsNullOrWhiteSpace(c)))
                {
                    CurrentUserService.InvalidateCache(code);
                }

                if (codes.Count < ids.Count)
                {
                    // 有用户查不到账号（例如被软删），无法确定其缓存键
                    InvalidateAll();
                }
            }
            catch
            {
                InvalidateAll();
            }
        }

        public async Task InvalidateGroupMembersAsync(long groupId)
        {
            try
            {
                var userIds = await _db.Queryable<SysUserGroupMember>()
                    .Where(m => m.GroupId == groupId)
                    .Select(m => m.UserId)
                    .ToListAsync();
                await InvalidateUsersAsync(userIds);
            }
            catch
            {
                InvalidateAll();
            }
        }

        public void InvalidateAll() => CurrentUserService.InvalidateCache();
    }
}

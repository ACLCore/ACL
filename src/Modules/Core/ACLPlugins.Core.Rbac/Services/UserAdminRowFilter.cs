using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Data.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 用户和用户关联表的行范围：组织管理员只能看到、改到自己能管的用户
    /// （<see cref="IOrgMembershipGuard.GetManagedUserIdsAsync"/>）。
    /// <para>平台管理员不限制；组织管理员按管理范围；普通用户按选人范围。</para>
    /// 同一个请求内只算一次。按实体名匹配：权限实体软链接进多个插件，不是同一个 CLR 类型。
    /// </summary>
    public sealed class UserAdminRowFilter : IEntityRowFilterByName
    {
        /// <summary>实体名 → 表示用户 Id 的列。</summary>
        private static readonly Dictionary<string, string> UserIdColumns = new(StringComparer.Ordinal)
        {
            [nameof(SysUser)] = nameof(SysUser.Id),
            [nameof(SysUserOrg)] = nameof(SysUserOrg.UserId),
            [nameof(SysUserGroupMember)] = nameof(SysUserGroupMember.UserId),
        };

        /// <summary>“能管的用户”由组织成员关系推导，新建用户还不在里面；新值由各表的保存规则把关。</summary>
        public bool CheckNewValues => false;

        public bool Accepts(Type entityType) => UserIdColumns.ContainsKey(entityType.Name);

        public async Task<LambdaExpression?> GetAsync(Type entityType, IServiceProvider sp)
        {
            var (all, ids) = await LoadAsync(sp);
            if (all) return null;
            var x = Expression.Parameter(entityType, "x");
            var column = Expression.Property(x, UserIdColumns[entityType.Name]);
            var contains = Expression.Call(Expression.Constant(ids), typeof(List<long>).GetMethod(nameof(List<long>.Contains))!, column);
            return Expression.Lambda(typeof(Func<,>).MakeGenericType(entityType, typeof(bool)), contains, x);
        }

        private bool _loaded;
        private List<long>? _ids;

        private (string?, string?, long, object?) _context;
        private async Task<(bool Unrestricted, List<long> Ids)> LoadAsync(IServiceProvider sp)
        {
            var session = sp.GetService<ICurrentUserService>();
            var key = (session?.UserId, session?.OrgId,
                ACLPlugins.Abstractions.Security.AuthorizationChanges.Generation,
                ACLPlugins.Abstractions.Security.AuthorizationOperation.Current);
            if (_context != key) { _context = key; _loaded = false; }
            if (!_loaded)
            {
                var guard = sp.GetService<IOrgMembershipGuard>();
                var current = sp.GetService<ICurrentUserService>();
                if (current == null || string.IsNullOrEmpty(current.UserId))
                {
                    // 没有登录用户：一律看不到（系统代码要读写用户表须显式 LoadAll）
                    _ids = new List<long>();
                }
                else if (guard == null)
                {
                    // 没有守卫时只放行超级管理员，其余一律看不到
                    var admin = sp.GetService<ICurrentUserService>()?.IsAdmin == true;
                    _ids = admin ? null : new List<long>();
                }
                else
                {
                    // 与 IUserPickScope / 组候选人 Lookup 同一套选人范围
                    var pick = sp.GetService<IUserPickScope>() ?? new UserPickScope(guard, current);
                    _ids = (await pick.GetPickableUserIdsAsync())?.ToList();
                }
                _loaded = true;
            }
            return (_ids == null, _ids ?? new List<long>());
        }
    }
}

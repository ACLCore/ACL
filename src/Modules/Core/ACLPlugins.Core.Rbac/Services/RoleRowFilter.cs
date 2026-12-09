using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using ACL.SharedEntities;
using ACLPlugins.Data.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services;

/// <summary>组织管理员只维护当前组织独有的角色；跨组织角色由平台管理员统一维护。</summary>
public sealed class RoleRowFilter : IEntityRowFilterByName
{
    public bool Accepts(Type type) => type.Name == nameof(SysRole);
    public bool CheckNewValues => false;

    public async Task<LambdaExpression?> GetAsync(Type type, IServiceProvider sp)
    {
        var current = sp.GetService<ICurrentUserService>();
        if (current != null && await current.IsUnrestrictedAsync()) return null;
        var org = current?.OrgId;
        var db = sp.GetRequiredService<ISqlSugarClient>();
        var ids = new List<long>();
        if (!string.IsNullOrWhiteSpace(org))
        {
            ids = await db.Queryable<SysRoleOrg>()
                .Where(scope => scope.OrgId == org && !scope.IsDeleted)
                .Where(scope => SqlFunc.Subqueryable<SysRoleOrg>()
                    .Where(other => other.RoleId == scope.RoleId && other.OrgId != org && !other.IsDeleted)
                    .NotAny())
                .Select(scope => scope.RoleId)
                .Distinct()
                .ToListAsync();
        }
        var x = Expression.Parameter(type, "x");
        var body = Expression.Call(Expression.Constant(ids), typeof(List<long>).GetMethod(nameof(List<long>.Contains))!,
            Expression.Property(x, nameof(SysRole.Id)));
        return Expression.Lambda(typeof(Func<,>).MakeGenericType(type, typeof(bool)), body, x);
    }
}

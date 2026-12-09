using System.Linq.Expressions;
using ACL.SharedEntities;
using ACLPlugins.Data.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
namespace ACLPlugins.Core.Rbac.Services;
public sealed class GroupAuthorizationRowFilter : IEntityRowFilterByName
{
    public bool Accepts(Type type) => type.Name is nameof(SysUserGroup) or nameof(SysUserGroupRole) or nameof(SysUserGroupScope);
    public bool CheckNewValues => false;
    public async Task<LambdaExpression?> GetAsync(Type type, IServiceProvider sp)
    {
        var current = sp.GetService<ICurrentUserService>();
        var ids = new List<long>();
        if (!string.IsNullOrEmpty(current?.UserId))
        {
            if (current.IsAdmin) return null;
            var guard = sp.GetService<IOrgMembershipGuard>();
            var codes = guard == null ? new List<string>() : (await guard.GetManagedOrgCodesAsync())?.ToList() ?? new List<string>();
            var db = sp.GetRequiredService<ISqlSugarClient>();
            ids = await db.Queryable<SysUserGroup>()
                .Where(x => x.OrgId == current.OrgId && codes.Contains(x.OrgId!) && !x.IsDeleted)
                .Select(x => x.Id).ToListAsync();
        }
        var x = Expression.Parameter(type, "x");
        return Expression.Lambda(typeof(Func<,>).MakeGenericType(type, typeof(bool)),
            Expression.Call(Expression.Constant(ids), typeof(List<long>).GetMethod(nameof(List<long>.Contains))!,
                Expression.Property(x, type.Name == nameof(SysUserGroup) ? "Id" : "GroupId")), x);
    }
}

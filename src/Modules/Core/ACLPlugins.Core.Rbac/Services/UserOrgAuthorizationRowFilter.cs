using System.Linq.Expressions;
using ACL.SharedEntities;
using ACLPlugins.Data.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services;

public sealed class UserOrgAuthorizationRowFilter : IEntityRowFilterByName
{
    public bool Accepts(Type type) => type.Name is nameof(SysUserOrgRole) or nameof(SysUserOrgScope);
    public bool CheckNewValues => false; // 保存规则验证父授权和委派权限。
    public async Task<LambdaExpression?> GetAsync(Type type, IServiceProvider sp)
    {
        var current = sp.GetService<ICurrentUserService>();
        var guard = sp.GetService<IOrgMembershipGuard>();
        var db = sp.GetRequiredService<ISqlSugarClient>();
        var roleRows = type.Name == nameof(SysUserOrgRole);
        List<long> ids = new();
        if (current != null && !string.IsNullOrEmpty(current.UserId))
        {
            if (current.IsAdmin) return null;
            if (guard != null)
            {
                var codes = await guard.GetManagedOrgCodesAsync();
                if (codes == null) return null;
                var list = codes.ToList();
                var memberships = db.Queryable<SysUserOrg>().Where(x => list.Contains(x.OrgId) && !x.IsDeleted);
                if (roleRows)
                {
                    var scopedRows = await db.Queryable<SysUserOrgRole>()
                        .InnerJoin<SysRole>((link, role) => link.RoleId == role.Id)
                        .InnerJoin<SysRoleOrg>((link, role, scope) => scope.RoleId == role.Id)
                        .Where((link, role, scope) => !link.IsDeleted && !role.IsDeleted && !scope.IsDeleted && list.Contains(scope.OrgId)
                            && SqlFunc.Subqueryable<SysUserOrg>().Where(member =>
                                member.UserId == link.UserId && member.OrgId == scope.OrgId && !member.IsDeleted).Any())
                        .Select((link, role, scope) => link.Id).ToListAsync();
                    ids = scopedRows.Distinct().ToList();
                }
                else ids = await memberships.Select(x => x.Id).ToListAsync();
            }
        }
        var x = Expression.Parameter(type, "x");
        return Expression.Lambda(typeof(Func<,>).MakeGenericType(type, typeof(bool)),
            Expression.Call(Expression.Constant(ids), typeof(List<long>).GetMethod(nameof(List<long>.Contains))!,
                Expression.Property(x, roleRows ? nameof(SysUserOrgRole.Id) : nameof(SysUserOrgScope.UserOrgId))), x);
    }
}

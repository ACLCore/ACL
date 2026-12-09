using System.Linq.Expressions;
using ACL.SharedEntities;
using ACLPlugins.Data.Security;
namespace ACLPlugins.Core.Rbac.Services;

/// <summary>组织实体的统一行过滤，覆盖列表、查询、导出、Lookup 和原行写入检查。</summary>
public sealed class OrganizationRowFilter : IEntityRowFilterByName
{
    public bool Accepts(Type type) => type.Name == nameof(SysOrg);
    public bool CheckNewValues => false; // 新建/移动节点由 SysOrgTreeRules 校验父节点权限。
    public async Task<LambdaExpression?> GetAsync(Type type, IServiceProvider sp)
    {
        var scope = await OrganizationVisibility.LoadAsync(sp);
        var codes = scope.Nodes.Select(x => x.OrgCode).ToList();
        var row = Expression.Parameter(type, "row");
        return Expression.Lambda(typeof(Func<,>).MakeGenericType(type, typeof(bool)),
            Expression.Call(Expression.Constant(codes), typeof(List<string>).GetMethod(nameof(List<string>.Contains))!,
                Expression.Property(row, nameof(SysOrg.OrgCode))), row);
    }
}

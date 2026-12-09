using System.Linq.Expressions;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Data.Security;

/// <summary>与会话 OrgId 隔离条件取交集，同时用于查询及新旧行写入检查。</summary>
public sealed class OrganizationNodeRowFilter<T> : IEntityRowFilter<T> where T : class
{
    public async Task<Expression<Func<T, bool>>?> GetAsync(IServiceProvider sp)
    {
        if (!typeof(IHasOrgNode).IsAssignableFrom(typeof(T))) return null;
        var current = sp.GetService<ICurrentUserService>();
        var scope = sp.GetService<IOrganizationDataScope>();
        if (current == null || string.IsNullOrEmpty(current.OrgId) || scope == null) return _ => false;
        var codes = (await scope.GetNodeCodesAsync(EntityPermission.For(typeof(T).Name, OrganizationDataOperation.ActionFor(typeof(T))))).ToList();
        var x = Expression.Parameter(typeof(T), "x");
        var contains = Expression.Call(Expression.Constant(codes), typeof(List<string>).GetMethod(nameof(List<string>.Contains))!, Expression.Property(x, nameof(IHasOrgNode.NodeCode)));
        var org = Expression.Equal(Expression.Property(x, nameof(IHasOrg.OrgId)), Expression.Constant(current.OrgId));
        return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(org, contains), x);
    }
}

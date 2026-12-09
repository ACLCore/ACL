using ACLPlugins.Data.Operations.Services;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Data.Operations;

/// <summary>一个 <see cref="DataOperations"/> 实例里各执行器共用的依赖：容器、页面解析、本容器的懒加载器。</summary>
internal sealed class OperationContext(IServiceProvider services)
{
    private IEntityLazyLoader? _lazyLoader;

    public IServiceProvider Services { get; } = services;

    public PageViewResolver Pages { get; } = new();

    /// <summary>本容器的懒加载器（与 includes 同一个行范围）；容器没登记时按同样规则就地建一个。</summary>
    public IEntityLazyLoader LazyLoader => _lazyLoader ??=
        Services.GetService<IEntityLazyLoader>()
        ?? new SqlSugarLazyLoader(Services.GetRequiredService<ISqlSugarClient>(), Services);

    /// <summary>实体所在库的连接（按 <c>[Database]</c> 路由）。</summary>
    public ISqlSugarClient Db(Type entityType)
        => SqlSugarDbRouter.Resolve(Services.GetRequiredService<ISqlSugarClient>(), entityType);
}

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ACLPlugins.Workflows.Abstractions;

public static class WorkflowServiceCollectionExtensions
{
    /// <summary>
    /// 注册空实现工作流服务：Workflows 插件未加载时，业务代码仍可正常解析依赖而不报错。
    /// </summary>
    public static IServiceCollection AddWorkflowFallbackServices(this IServiceCollection services)
    {
        services.TryAddScoped<IWorkflowManager, NullWorkflowManager>();
        services.TryAddScoped<IWorkflowDebugger, NullWorkflowDebugger>();
        services.TryAddScoped<IWorkflowQueryService, NullWorkflowQueryService>();
        services.TryAddScoped<IWorkflowDefinitionStore, NullWorkflowDefinitionStore>();
        services.TryAddSingleton<IActivityRegistry, NullActivityRegistry>();
        services.TryAddScoped<ACLPlugins.Workflows.Services.IWorkflowBlueprintValidator, ACLPlugins.Workflows.Services.NullWorkflowBlueprintValidator>();
        return services;
    }
}

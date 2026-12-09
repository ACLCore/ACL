using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ACLPlugins.Workflows.Abstractions;

public static class WorkflowServiceCollectionExtensions
{
    /// <summary>
    /// 为容器注入兜底的工作流服务（当 Workflows 插件未加载时，确保业务代码不抛 DI 异常，静默降级）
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

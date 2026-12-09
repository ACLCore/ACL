using Microsoft.Extensions.Logging;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流插件未加载时的调试降级空实现
/// </summary>
public sealed class NullWorkflowDebugger : IWorkflowDebugger
{
    private readonly ILogger<NullWorkflowDebugger> _logger;

    public NullWorkflowDebugger(ILogger<NullWorkflowDebugger> logger)
    {
        _logger = logger;
    }

    public Task<WorkflowDebugResult> DebugAsync(
        string blueprintJson,
        IDictionary<string, object?>? input = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("[WorkflowEngine] 工作流引擎未启用，沙箱调试已忽略");
        return Task.FromResult(WorkflowDebugResult.Empty("工作流引擎未启用，无法调试"));
    }
}

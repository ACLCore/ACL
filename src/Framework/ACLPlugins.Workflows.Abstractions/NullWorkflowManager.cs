using Microsoft.Extensions.Logging;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流插件未加载时的默认空实现：
/// 静默直通降级，记录警告/信息日志，避免业务代码因找不到工作流服务而中断。
/// </summary>
public sealed class NullWorkflowManager : IWorkflowManager
{
    private readonly ILogger<NullWorkflowManager> _logger;

    public NullWorkflowManager(ILogger<NullWorkflowManager> logger)
    {
        _logger = logger;
    }

    public Task<IReadOnlyList<WorkflowExecutionResult>> TriggerEventAsync(
        string activityName,
        IDictionary<string, object?>? input = null,
        string? correlationId = null,
        string? targetActivityId = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[WorkflowEngine] 工作流引擎未启用或插件未加载。事件 '{ActivityName}' (TargetId: {TargetId}) 已直通忽略 (CorrelationId: {CorrelationId})",
            activityName, targetActivityId ?? "<null>", correlationId ?? "<null>");

        return Task.FromResult<IReadOnlyList<WorkflowExecutionResult>>(Array.Empty<WorkflowExecutionResult>());
    }

    public Task<WorkflowExecutionResult> StartDefinitionAsync(
        long definitionId,
        IDictionary<string, object?>? input = null,
        string? correlationId = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[WorkflowEngine] 工作流引擎未启用。StartDefinition {DefinitionId} 已忽略 (CorrelationId: {CorrelationId})",
            definitionId, correlationId ?? "<null>");
        return Task.FromResult(WorkflowExecutionResult.Unavailable("工作流引擎未启用"));
    }

    public Task<WorkflowExecutionResult> ResumeInstanceAsync(
        long instanceId,
        IDictionary<string, object?>? input = null,
        string? targetActivityId = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[WorkflowEngine] 工作流引擎未启用。ResumeInstance {InstanceId} 已忽略",
            instanceId);
        return Task.FromResult(WorkflowExecutionResult.Unavailable("工作流引擎未启用"));
    }
}

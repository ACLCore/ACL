using ACL.SharedEntities;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// Workflows 插件未加载时的空实现，避免 Host 转发解析失败。
/// </summary>
public sealed class NullWorkflowDefinitionStore : IWorkflowDefinitionStore
{
    private readonly ILogger<NullWorkflowDefinitionStore> _logger;

    public NullWorkflowDefinitionStore(ILogger<NullWorkflowDefinitionStore> logger)
    {
        _logger = logger;
    }

    public Task<WorkflowDefinition?> GetByIdAsync(long id)
    {
        LogOnce();
        return Task.FromResult<WorkflowDefinition?>(null);
    }

    public Task<WorkflowDefinition?> GetByNameAsync(string name)
    {
        LogOnce();
        return Task.FromResult<WorkflowDefinition?>(null);
    }

    public Task<WorkflowDefinition?> GetOnlineByNameAsync(string name)
    {
        LogOnce();
        return Task.FromResult<WorkflowDefinition?>(null);
    }

    public Task<IReadOnlyList<WorkflowDefinition>> GetHistoryByNameAsync(string name)
    {
        LogOnce();
        return Task.FromResult<IReadOnlyList<WorkflowDefinition>>(Array.Empty<WorkflowDefinition>());
    }

    public Task<IReadOnlyList<WorkflowDefinition>> GetByStartActivityAsync(string activityName)
    {
        LogOnce();
        return Task.FromResult<IReadOnlyList<WorkflowDefinition>>(Array.Empty<WorkflowDefinition>());
    }

    public Task<IReadOnlyList<WorkflowDefinition>> GetListAsync()
    {
        LogOnce();
        return Task.FromResult<IReadOnlyList<WorkflowDefinition>>(Array.Empty<WorkflowDefinition>());
    }

    public Task SaveAsync(WorkflowDefinition definition)
    {
        LogOnce();
        return Task.CompletedTask;
    }

    public Task<bool> TryClaimTimerSlotAsync(
        long definitionId,
        DateTime slotUtc,
        DateTime nowUtc,
        DateTime? nextRunUtc,
        CancellationToken cancellationToken = default)
    {
        LogOnce();
        return Task.FromResult(false);
    }

    public Task<WorkflowDefinition> BringOnlineAsync(long definitionId, string? note = null, DateTimeOffset? now = null)
    {
        LogOnce();
        throw new InvalidOperationException("工作流插件未加载，无法上线流程。");
    }

    public Task<WorkflowDefinition> TakeOfflineAsync(long definitionId, string? reason = null)
    {
        LogOnce();
        throw new InvalidOperationException("工作流插件未加载，无法下线流程。");
    }

    private void LogOnce()
    {
        _logger.LogInformation("[WorkflowEngine] 工作流定义存储未启用（NullWorkflowDefinitionStore）");
    }
}

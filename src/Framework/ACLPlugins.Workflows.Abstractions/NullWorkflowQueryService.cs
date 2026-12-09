using ACLPlugins.Workflows.Abstractions.Models;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流插件未加载时的只读查询降级空实现
/// </summary>
public sealed class NullWorkflowQueryService : IWorkflowQueryService
{
    public Task<WorkflowTimelineDto?> GetTimelineAsync(string correlationId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<WorkflowTimelineDto?>(null);
    }

    public Task<bool> HasPendingApprovalAsync(string correlationId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(false);
    }

    public Task<WorkflowTimelineDto?> GetTimelineByInstanceIdAsync(long instanceId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<WorkflowTimelineDto?>(null);
    }

    public Task<IReadOnlyList<WorkflowRunLogDto>> ListRunsByDefinitionAsync(
        long definitionId,
        int take = 50,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        WorkflowStatus? status = null,
        int skip = 0,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<WorkflowRunLogDto>>([]);
    }

    public Task<WorkflowRunCounts> CountRunsByDefinitionAsync(
        long definitionId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new WorkflowRunCounts());
    }

    public Task<WorkflowRunLogDto?> GetRunByInstanceIdAsync(long instanceId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<WorkflowRunLogDto?>(null);
    }
}

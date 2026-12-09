using ACLPlugins.Workflows.Abstractions.Models;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流只读查询服务契约（供前端卡片页、时间轴部件调用）
/// </summary>
public interface IWorkflowQueryService
{
    /// <summary>
    /// 获取指定业务关联标识（如 "QMS.Audit:123"）的工作流时间轴进展
    /// </summary>
    Task<WorkflowTimelineDto?> GetTimelineAsync(string correlationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 判断指定业务对象当前是否有阻断中的待办审批/操作
    /// </summary>
    Task<bool> HasPendingApprovalAsync(string correlationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取指定工作流实例 Id 的时间轴进展
    /// </summary>
    Task<WorkflowTimelineDto?> GetTimelineByInstanceIdAsync(long instanceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 列出指定业务流程（按 Name 聚合所有版本）的最近运行实例（供运行日志）
    /// </summary>
    Task<IReadOnlyList<WorkflowRunLogDto>> ListRunsByDefinitionAsync(
        long definitionId,
        int take = 50,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        WorkflowStatus? status = null,
        int skip = 0,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 按流程 Name 聚合当前行 + 历史快照，统计总/成功/失败。
    /// </summary>
    Task<WorkflowRunCounts> CountRunsByDefinitionAsync(
        long definitionId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 按实例 Id 取一次运行（运行日志点「查看跟踪」进入画板回放）
    /// </summary>
    Task<WorkflowRunLogDto?> GetRunByInstanceIdAsync(long instanceId, CancellationToken cancellationToken = default);
}

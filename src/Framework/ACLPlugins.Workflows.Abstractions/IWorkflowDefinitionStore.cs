using ACL.SharedEntities;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流定义持久化契约（Host Blazor 设计器经 Shell 转发注入）。
/// 一个流程始终只有一条主记录：未上线的修改存在主记录的 DraftJson 上，
/// 上线时把被替换掉的蓝图留成一条历史快照（Archived），只服务在途实例与回滚。
/// </summary>
public interface IWorkflowDefinitionStore
{
    Task<WorkflowDefinition?> GetByIdAsync(long id);

    /// <summary>按流程标识取主记录（不含历史快照）。</summary>
    Task<WorkflowDefinition?> GetByNameAsync(string name);

    /// <summary>按流程标识取已上线的流程，没上线返回 null。</summary>
    Task<WorkflowDefinition?> GetOnlineByNameAsync(string name);

    /// <summary>历史蓝图快照，新到旧。</summary>
    Task<IReadOnlyList<WorkflowDefinition>> GetHistoryByNameAsync(string name);

    /// <summary>按起始活动找能被该事件触发的流程，只返回已上线的。</summary>
    Task<IReadOnlyList<WorkflowDefinition>> GetByStartActivityAsync(string activityName);

    /// <summary>所有流程主记录（不含历史快照）。</summary>
    Task<IReadOnlyList<WorkflowDefinition>> GetListAsync();

    Task SaveAsync(WorkflowDefinition definition);

    /// <summary>
    /// 原子尝试占有定时触发槽位（多机防双开核心）。
    /// WHERE: Id = @id AND (LastFiredAt IS NULL OR LastFiredAt &lt; slotUtc)
    /// SET:   LastFiredAt = nowUtc (防追赶), NextRunAt = nextRunUtc
    /// 返回 true 表示当前节点成功占槽；返回 false 表示已被其他节点抢占，调用方必须立即退出。
    /// </summary>
    Task<bool> TryClaimTimerSlotAsync(
        long definitionId,
        DateTime slotUtc,
        DateTime nowUtc,
        DateTime? nextRunUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 上线：把未上线的修改提升为生效蓝图。原生效蓝图会留成历史快照，
    /// 该流程已有的实例整体改钉到快照上，保证在途单据继续按出生时的蓝图跑。
    /// 可选传入 now 用于测试固定时钟注入，生产默认取当前 UTC。
    /// </summary>
    Task<WorkflowDefinition> BringOnlineAsync(long definitionId, string? note = null, DateTimeOffset? now = null);

    /// <summary>下线：只拦新实例，在途实例继续跑完。</summary>
    Task<WorkflowDefinition> TakeOfflineAsync(long definitionId, string? reason = null);
}

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流管理器。业务插件只注入此接口。
/// </summary>
public interface IWorkflowManager
{
    /// <summary>唤醒匹配的挂起实例，并启动以该事件为起点的已启用流程。</summary>
    /// <param name="activityName">事件活动类型名。</param>
    /// <param name="correlationId">业务关联号，用来隔开不同单据。</param>
    /// <param name="targetActivityId">同名事件有多个时，指定节点 Id。</param>
    Task<IReadOnlyList<WorkflowExecutionResult>> TriggerEventAsync(
        string activityName,
        IDictionary<string, object?>? input = null,
        string? correlationId = null,
        string? targetActivityId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 按流程定义 Id 启动一个新实例（只跑这一张图，不按事件名广播）。
    /// 供设计器「启动实例」使用；业务单据仍走 TriggerEventAsync。
    /// </summary>
    Task<WorkflowExecutionResult> StartDefinitionAsync(
        long definitionId,
        IDictionary<string, object?>? input = null,
        string? correlationId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 唤醒指定挂起实例继续执行，不启动其它流程。
    /// </summary>
    Task<WorkflowExecutionResult> ResumeInstanceAsync(
        long instanceId,
        IDictionary<string, object?>? input = null,
        string? targetActivityId = null,
        CancellationToken cancellationToken = default);
}

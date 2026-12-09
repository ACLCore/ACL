namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流活动节点。任务与外部等待都实现此接口。
/// </summary>
public interface IActivity
{
    /// <summary>
    /// 活动类型唯一名称（如 "UserApproval", "UpdateAuditStatus", "RouteStep"）
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 活动友好显示名称（如 "人工审批", "更新状态", "工序流转"）
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// 活动分类（触发器 / 流程控制 / 数据处理 / 人工任务 / 业务动作 / 工具）
    /// </summary>
    string Category { get; }

    /// <summary>
    /// 获取当前活动所有可能产生的分支出口名称（如 ["Done"] 或 ["Approved", "Rejected"]）
    /// </summary>
    IEnumerable<string> GetPossibleOutcomes();

    /// <summary>
    /// 首次流转至该节点时的执行入口
    /// </summary>
    Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext context, ActivityContext activityContext);

    /// <summary>
    /// 挂起后被外部事件唤醒时的执行入口
    /// </summary>
    Task<ActivityExecutionResult> ResumeAsync(WorkflowExecutionContext context, ActivityContext activityContext);

    /// <summary>
    /// 是否满足执行前置条件（默认为 true）
    /// </summary>
    Task<bool> CanExecuteAsync(WorkflowExecutionContext context, ActivityContext activityContext);
}

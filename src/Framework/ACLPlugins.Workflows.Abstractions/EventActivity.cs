namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 可挂起等待外部信号的活动。首次执行时挂起；外部事件匹配活动名和关联号后唤醒。
/// </summary>
public abstract class EventActivity : IActivity
{
    public abstract string Name { get; }
    public abstract string DisplayName { get; }
    public virtual string Category => ActivityCategories.Human;

    public virtual IEnumerable<string> GetPossibleOutcomes() => ["Done"];

    /// <summary>
    /// 首次流转到该事件节点时，挂起工作流分支
    /// </summary>
    public virtual Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext context, ActivityContext activityContext)
        => Task.FromResult(ActivityExecutionResult.Halt());

    /// <summary>
    /// 外部事件唤醒该节点时的逻辑处理
    /// </summary>
    public abstract Task<ActivityExecutionResult> ResumeAsync(WorkflowExecutionContext context, ActivityContext activityContext);

    public virtual Task<bool> CanExecuteAsync(WorkflowExecutionContext context, ActivityContext activityContext)
        => Task.FromResult(true);
}

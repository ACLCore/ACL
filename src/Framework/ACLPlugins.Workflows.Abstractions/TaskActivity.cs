namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 任务活动基类：执行具体逻辑并自动向前流转（默认分支 "Done"），不挂起工作流。
/// 适用于：自动更新状态、发送通知、计算、调用外部接口等。
/// </summary>
public abstract class TaskActivity : IActivity
{
    public abstract string Name { get; }
    public abstract string DisplayName { get; }
    public virtual string Category => "任务";

    public virtual IEnumerable<string> GetPossibleOutcomes() => ["Done"];

    public abstract Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext context, ActivityContext activityContext);

    public virtual Task<ActivityExecutionResult> ResumeAsync(WorkflowExecutionContext context, ActivityContext activityContext)
        => Task.FromResult(ActivityExecutionResult.Done());

    public virtual Task<bool> CanExecuteAsync(WorkflowExecutionContext context, ActivityContext activityContext)
        => Task.FromResult(true);
}

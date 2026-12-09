namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 活动节点执行结果
/// </summary>
public sealed class ActivityExecutionResult
{
    /// <summary>
    /// 是否阻断/挂起当前工作流分支（等待外部唤醒）
    /// </summary>
    public bool IsHalted { get; private init; }

    /// <summary>
    /// 活动产生的分支结果/出口名称集合（如 "Done", "Approved", "Rejected"）
    /// </summary>
    public IReadOnlyList<string> Outcomes { get; private init; } = Array.Empty<string>();

    /// <summary>
    /// 是否为显式空出口（执行完毕但本次不向任何下游推进）。
    /// 典型场景：JoinActivity 未集齐全部分支时返回此结果，
    /// 引擎将跳过下游推进并继续处理调度栈中的兄弟分支。
    /// 与 IsHalted 的区别：IsHalted 需要外部事件唤醒；IsExplicitNoOutcome 不挂起，自然继续。
    /// </summary>
    public bool IsExplicitNoOutcome { get; private init; }

    private ActivityExecutionResult() { }

    /// <summary>
    /// 产生挂起结果（EventActivity 首次 Execute 时返回）
    /// </summary>
    public static ActivityExecutionResult Halt() => new() { IsHalted = true };

    /// <summary>
    /// 产生指定的分支结果
    /// </summary>
    public static ActivityExecutionResult Outcome(string outcome) => new() { Outcomes = [outcome] };

    /// <summary>
    /// 产生多个分支结果
    /// </summary>
    public static ActivityExecutionResult FromOutcomes(params string[] outcomes) => new() { Outcomes = outcomes };

    /// <summary>
    /// 默认完成结果（"Done"）
    /// </summary>
    public static ActivityExecutionResult Done() => Outcome("Done");

    /// <summary>
    /// 显式空出口结果：活动执行完毕，但本次不向任何下游推进。
    /// 用于 JoinActivity 在等待兄弟分支到达时返回，
    /// 引擎将跳过下游推进继续处理调度栈中的其他分支。
    /// </summary>
    public static ActivityExecutionResult NoOutcomes() => new() { IsExplicitNoOutcome = true };
}

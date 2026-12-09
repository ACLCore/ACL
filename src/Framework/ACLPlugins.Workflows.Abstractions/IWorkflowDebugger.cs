namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 设计期沙箱调试契约。不落 WF_INSTANCE、不走生产 TriggerEvent 入口。
/// </summary>
public interface IWorkflowDebugger
{
    Task<WorkflowDebugResult> DebugAsync(
        string blueprintJson,
        IDictionary<string, object?>? input = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 一次沙箱调试的汇总结果
/// </summary>
public sealed class WorkflowDebugResult
{
    public WorkflowStatus Status { get; init; } = WorkflowStatus.Idle;
    public string? FaultMessage { get; init; }
    public IReadOnlyList<WorkflowDebugStep> Steps { get; init; } = [];
    public IReadOnlyList<string> ExecutedActivityIds { get; init; } = [];
    public IReadOnlyList<BlockingActivity> BlockingActivities { get; init; } = [];
    public IReadOnlyDictionary<string, object?> State { get; init; }
        = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, object?> Output { get; init; }
        = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    public static WorkflowDebugResult Empty(string? fault = null) => new()
    {
        Status = string.IsNullOrWhiteSpace(fault) ? WorkflowStatus.Idle : WorkflowStatus.Faulted,
        FaultMessage = fault
    };
}

/// <summary>
/// 沙箱调试单步轨迹
/// </summary>
public sealed class WorkflowDebugStep
{
    public int Index { get; init; }
    public string ActivityId { get; init; } = string.Empty;
    public string ActivityName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public IReadOnlyList<string> Outcomes { get; init; } = [];
    public bool Halted { get; init; }
    public bool Skipped { get; init; }
    public string? Message { get; init; }
    public long? DurationMs { get; init; }
    public string? StateJson { get; init; }
    public string? InputJson { get; init; }
    public string? OutputJson { get; init; }
}

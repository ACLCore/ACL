using ACLPlugins.Abstractions.Extensions;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 单个节点一次执行的入参/出参流水。持久化在实例 StepLogJson，调试与运行日志共用。
/// 读写统一走 <see cref="WorkflowInstanceRuntime"/>，这里只描述形状。
/// </summary>
public sealed class WorkflowStepLog
{
    public int Index { get; set; }
    public string ActivityId { get; set; } = string.Empty;
    public string ActivityName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Status { get; set; } = "Completed";
    public List<string> Outcomes { get; set; } = [];
    public Dictionary<string, object?> Input { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, object?> Output { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? Message { get; set; }

    /// <summary>
    /// 该步从调度到记日志的墙钟耗时。历史流水没有该字段时为 null，不能当成 0ms。
    /// </summary>
    public long? DurationMs { get; set; }

    public static string FormatStatus(string? status)
        => TryParseStatus(status, out var value)
            ? value.GetDisplayName()
            : (string.IsNullOrWhiteSpace(status) ? WorkflowStepStatus.Completed.GetDisplayName() : status);

    public static bool TryParseStatus(string? status, out WorkflowStepStatus value)
        => Enum.TryParse(status, ignoreCase: true, out value);

    public static string? FormatDuration(long? durationMs)
    {
        if (durationMs is null) return null;
        if (durationMs.Value <= 0) return "<1ms";
        if (durationMs.Value < 1000) return $"{durationMs.Value}ms";
        if (durationMs.Value < 60_000) return $"{durationMs.Value / 1000.0:F1}s";
        var ts = TimeSpan.FromMilliseconds(durationMs.Value);
        return $"{(int)ts.TotalMinutes}分{ts.Seconds}秒";
    }
}

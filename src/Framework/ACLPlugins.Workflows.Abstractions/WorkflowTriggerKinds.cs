using System.ComponentModel.DataAnnotations;
using ACLPlugins.Abstractions.Extensions;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 实例怎么诞生。列表文案走 <see cref="DisplayAttribute"/>；蓝图存的是活动名，不是枚举名。
/// 业务事件种类开放，不能收进枚举。
/// </summary>
public enum WorkflowTriggerKind
{
    [Display(Name = "手动")]
    Manual = 0,

    [Display(Name = "HTTP")]
    Http = 1,

    [Display(Name = "定时")]
    Timer = 2,

    [Display(Name = "业务事件")]
    BusinessEvent = 9
}

/// <summary>
/// 活动名 ↔ <see cref="WorkflowTriggerKind"/>。过站扫码、报工是中途信号，不在这里。
/// </summary>
public static class WorkflowTriggerKinds
{
    public const string ManualActivity = "Start";
    public const string HttpActivity = "HttpTrigger";
    public const string TimerActivity = "TimerTrigger";

    public static string Manual => WorkflowTriggerKind.Manual.GetDisplayName();
    public static string Http => WorkflowTriggerKind.Http.GetDisplayName();
    public static string Timer => WorkflowTriggerKind.Timer.GetDisplayName();
    public static string BusinessEvent => WorkflowTriggerKind.BusinessEvent.GetDisplayName();

    /// <summary>查询下拉 Key 必须是活动名，才能对上 StartActivityName。</summary>
    public static IReadOnlyList<EnumOption> QueryOptions { get; } =
    [
        Option(ManualActivity, WorkflowTriggerKind.Manual),
        Option(HttpActivity, WorkflowTriggerKind.Http),
        Option(TimerActivity, WorkflowTriggerKind.Timer)
    ];

    public static WorkflowTriggerKind MapActivity(string? activityName)
    {
        if (string.Equals(activityName, ManualActivity, StringComparison.OrdinalIgnoreCase))
            return WorkflowTriggerKind.Manual;
        if (string.Equals(activityName, HttpActivity, StringComparison.OrdinalIgnoreCase))
            return WorkflowTriggerKind.Http;
        if (string.Equals(activityName, TimerActivity, StringComparison.OrdinalIgnoreCase))
            return WorkflowTriggerKind.Timer;
        return WorkflowTriggerKind.BusinessEvent;
    }

    public static string Format(string? activityName, string? displayName)
    {
        var kind = MapActivity(activityName);
        var label = kind.GetDisplayName();
        if (kind != WorkflowTriggerKind.BusinessEvent)
            return label;

        var detail = FirstNonEmpty(displayName, activityName);
        return string.IsNullOrWhiteSpace(detail) ? label : $"{label}（{detail}）";
    }

    private static EnumOption Option(string activityName, WorkflowTriggerKind kind)
        => new() { Key = activityName, RawValue = activityName, Label = kind.GetDisplayName() };

    private static string FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;
}

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 活动组件元数据描述符（只存类型与元数据，无状态，可在 Singleton 容器中安全缓存）
/// </summary>
public sealed class ActivityDescriptor
{
    public string Name { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Category { get; init; } = "任务";
    public Type ActivityType { get; init; } = null!;
    public IReadOnlyList<string> PossibleOutcomes { get; init; } = [];
    public IReadOnlyList<ActivityPropertyDescriptor> Properties { get; init; } = [];
    public string? SummaryTemplate { get; init; }
    public string? SummaryFallback { get; init; }
    public ActivitySideEffect SideEffect { get; init; } = ActivitySideEffect.None;

    /// <summary>可作为流程起点（触发器），供设计器区分「选择触发器」与「选择节点」两个列表。</summary>
    public bool CanStartWorkflow { get; init; }

    /// <summary>一句话说明，显示在设计器选型列表里。</summary>
    public string? Description { get; init; }

    public ActivityDescriptor() { }

    public ActivityDescriptor(IActivity prototype, Type activityType)
    {
        Name = prototype.Name;
        DisplayName = prototype.DisplayName;
        Category = prototype.Category;
        ActivityType = activityType;
        PossibleOutcomes = prototype.GetPossibleOutcomes().ToArray();
    }
}

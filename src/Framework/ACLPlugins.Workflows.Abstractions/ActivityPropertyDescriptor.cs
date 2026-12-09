namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 活动设计期属性的可序列化描述符（不要把 Attribute 实例塞进 Registry）。
/// </summary>
public sealed class ActivityPropertyDescriptor
{
    public string Name { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public ActivityPropertyType Type { get; init; } = ActivityPropertyType.String;
    public bool Required { get; init; }
    public string? DefaultValue { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string> Options { get; init; } = [];
    public bool AffectsOutcomes { get; init; }
}

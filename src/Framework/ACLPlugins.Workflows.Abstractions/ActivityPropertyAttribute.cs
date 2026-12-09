namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 声明活动的设计期可配置属性（类级别、可重复）。
/// 活动执行仍从 ActivityContext.GetProperty 读取，本特性只供设计器 Schema 渲染。
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class ActivityPropertyAttribute : Attribute
{
    public string Name { get; }
    public string DisplayName { get; set; } = string.Empty;
    public ActivityPropertyType Type { get; set; } = ActivityPropertyType.String;
    public bool Required { get; set; }
    public string? DefaultValue { get; set; }
    public string? Description { get; set; }
    public string[] Options { get; set; } = [];

    /// <summary>
    /// 为 true 时该属性决定节点出口，检查器应用更改后必须重建 X6 端口。
    /// </summary>
    public bool AffectsOutcomes { get; set; }

    public ActivityPropertyAttribute(string name)
    {
        Name = name;
    }
}

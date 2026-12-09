namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 声明活动的元数据特性（供设计器托盘与注册中心精准提取，不受构造函数或反射实例化限制）
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class ActivityAttribute : Attribute
{
    public string Name { get; }
    public string DisplayName { get; }
    public string Category { get; set; } = ActivityCategories.Utility;
    public string[] PossibleOutcomes { get; set; } = ["Done"];

    /// <summary>节点卡片副标题模板，占位符为属性名，如 "并行: {Branches}"。</summary>
    public string? SummaryTemplate { get; set; }

    /// <summary>必填占位符为空、或全部占位符都空时的回落文案。</summary>
    public string? SummaryFallback { get; set; }

    /// <summary>
    /// 是否可作为流程起点（触发器）。
    /// 设计器「选择触发器」只列出此项为 true 的活动；
    /// UserApproval、Operation 这类流程中途挂起等待的 EventActivity 应保持 false。
    /// </summary>
    public bool CanStartWorkflow { get; set; }

    /// <summary>一句话说明，显示在设计器选型列表里。</summary>
    public string? Description { get; set; }

    /// <summary>外部副作用。沙箱调试时由引擎拦截，活动体内不必再写 IsDryRun。</summary>
    public ActivitySideEffect SideEffect { get; set; } = ActivitySideEffect.None;

    public ActivityAttribute(string name, string displayName)
    {
        Name = name;
        DisplayName = displayName;
    }

    public ActivityAttribute(string name, string displayName, string category, params string[] outcomes)
    {
        Name = name;
        DisplayName = displayName;
        Category = category;
        PossibleOutcomes = outcomes.Length > 0 ? outcomes : ["Done"];
    }
}

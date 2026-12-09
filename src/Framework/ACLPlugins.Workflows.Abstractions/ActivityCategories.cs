namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 活动分类：按「在流程里扮演什么角色」划分，不按业务域划分。
/// 设计器选型面板的页签、节点配色与图标都以此为准，新增活动必须落到其中之一。
/// </summary>
public static class ActivityCategories
{
    /// <summary>发起流程的入口：手动、HTTP、业务事件</summary>
    public const string Trigger = "触发器";

    /// <summary>走向控制：分支、并行、汇聚、子流程、结束</summary>
    public const string Flow = "流程控制";

    /// <summary>变量与数据加工</summary>
    public const string Data = "数据处理";

    /// <summary>需要人或现场信号才能继续的等待节点</summary>
    public const string Human = "人工任务";

    /// <summary>会写业务库或调用业务服务的动作</summary>
    public const string Action = "业务动作";

    /// <summary>日志、调试等辅助节点</summary>
    public const string Utility = "工具";

    /// <summary>展示顺序：按流程搭建的自然顺序，未知分类兜底排末尾</summary>
    public static readonly string[] DisplayOrder = [Trigger, Flow, Data, Human, Action, Utility];

    /// <summary>取分类的展示序号，未知分类返回末尾序号</summary>
    public static int RankOf(string? category)
    {
        var index = Array.IndexOf(DisplayOrder, category ?? string.Empty);
        return index < 0 ? DisplayOrder.Length : index;
    }
}

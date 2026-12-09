namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 活动对外部世界的副作用类型。沙箱调试由调度器按此拦截，不依赖活动内部自觉。
/// </summary>
public enum ActivitySideEffect
{
    None = 0,
    Database = 1,
    ExternalHttp = 2,
    MessageBus = 3
}

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流插件未加载时的活动元数据注册表降级空实现
/// </summary>
public sealed class NullActivityRegistry : IActivityRegistry
{
    public void Register<TActivity>() where TActivity : class, IActivity { }
    public void Register(Type activityType) { }
    public ActivityDescriptor? GetDescriptor(string name) => null;
    public IReadOnlyList<ActivityDescriptor> GetAllDescriptors() => Array.Empty<ActivityDescriptor>();
}

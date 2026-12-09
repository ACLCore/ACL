namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 全局活动类型与元数据注册中心契约（单例无状态，防服务越界捕获）
/// </summary>
public interface IActivityRegistry
{
    void Register<TActivity>() where TActivity : class, IActivity;
    void Register(Type activityType);
    ActivityDescriptor? GetDescriptor(string name);
    IReadOnlyList<ActivityDescriptor> GetAllDescriptors();
}

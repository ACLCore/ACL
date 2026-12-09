namespace ACLPlugins.Abstractions.Services
{
    /// <summary>
    /// 在 Host Blazor 页面会话中按需从当前插件 Shell 解析接口代理，
    /// 使插件组件无需在 Host 侧逐条登记转发即可安全调用本插件或其他插件的服务。
    /// </summary>
    public interface IShellServiceResolver
    {
        /// <summary>
        /// 解析必选插件接口代理。仅允许接口类型；Shell 未就绪或服务未注册时抛 <see cref="System.InvalidOperationException"/>。
        /// </summary>
        TService Resolve<TService>() where TService : class;

        /// <summary>
        /// 解析可选插件接口代理。仅允许接口类型；Shell 未就绪或服务未注册时返回 <c>null</c>。
        /// </summary>
        TService? TryResolve<TService>() where TService : class;
    }
}

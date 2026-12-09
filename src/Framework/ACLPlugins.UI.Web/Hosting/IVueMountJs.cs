namespace ACLPlugins.Core.Hosting;

/// <summary>
/// 浏览器端 Vue 挂载契约。实现必须把 Blazor 连接断开 / 取消映射为 <see cref="VueMountJsResult.Aborted"/>，
/// 而不是抛给页面。
/// </summary>
public interface IVueMountJs
{
    Task<VueMountJsResult> LoadAsync(string containerId, string scriptUrl, object? props, CancellationToken cancellationToken);

    Task<VueMountJsResult> UpdatePropsAsync(string containerId, object? props, CancellationToken cancellationToken);

    Task<VueMountJsResult> UnmountAsync(string containerId, CancellationToken cancellationToken);
}

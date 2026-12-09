namespace ACLPlugins.Core.Hosting;

/// <summary>浏览器端 Vue 挂载桥的一次调用结果。</summary>
public enum VueMountJsResult
{
    /// <summary>JS 调用完成。</summary>
    Completed,

    /// <summary>目标容器上没有可更新的 Vue 实例（应回退为重新加载）。</summary>
    Missing,

    /// <summary>Blazor 连接断开、组件已卸或调用被取消；本次未生效。</summary>
    Aborted
}

using Microsoft.JSInterop;

namespace ACLPlugins.Core.Hosting;

/// <summary>把 <see cref="IJSRuntime"/> 映射到 <c>acl-plugin-mount.js</c> 的三个函数。</summary>
public sealed class JsRuntimeVueMountJs : IVueMountJs
{
    public const string LoadFunction = "loadVuePlugin";
    public const string UpdatePropsFunction = "updateVuePluginProps";
    public const string UnmountFunction = "unmountVuePlugin";

    private readonly IJSRuntime _js;

    public JsRuntimeVueMountJs(IJSRuntime js)
    {
        _js = js ?? throw new ArgumentNullException(nameof(js));
    }

    public async Task<VueMountJsResult> LoadAsync(string containerId, string scriptUrl, object? props, CancellationToken cancellationToken)
    {
        try
        {
            await _js.InvokeVoidAsync(LoadFunction, cancellationToken, containerId, scriptUrl, props);
            return VueMountJsResult.Completed;
        }
        catch (Exception ex) when (IsCircuitGone(ex))
        {
            return VueMountJsResult.Aborted;
        }
    }

    public async Task<VueMountJsResult> UpdatePropsAsync(string containerId, object? props, CancellationToken cancellationToken)
    {
        try
        {
            var updated = await _js.InvokeAsync<bool>(UpdatePropsFunction, cancellationToken, containerId, props);
            return updated ? VueMountJsResult.Completed : VueMountJsResult.Missing;
        }
        catch (Exception ex) when (IsCircuitGone(ex))
        {
            return VueMountJsResult.Aborted;
        }
    }

    public async Task<VueMountJsResult> UnmountAsync(string containerId, CancellationToken cancellationToken)
    {
        try
        {
            await _js.InvokeVoidAsync(UnmountFunction, cancellationToken, containerId);
            return VueMountJsResult.Completed;
        }
        catch (Exception ex) when (IsCircuitGone(ex))
        {
            return VueMountJsResult.Aborted;
        }
    }

    /// <summary>Blazor Server 电路已断或调用已被取消——这是生命周期信号，不是页面错误。</summary>
    public static bool IsCircuitGone(Exception exception)
    {
        if (exception is JSDisconnectedException or OperationCanceledException)
            return true;
        return exception is InvalidOperationException ex
            && ex.Message.Contains("JavaScript interop", StringComparison.OrdinalIgnoreCase);
    }
}

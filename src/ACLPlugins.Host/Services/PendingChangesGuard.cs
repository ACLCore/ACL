using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.JSInterop;

namespace ACLPlugins.Host.Services;

/// <summary>
/// 页面会话级离开确认守卫：按需懒加载 <c>pendingChanges.js</c> 并在整个页面会话周期内复用模块引用。
/// 避免在 <c>MainLayout.OnAfterRenderAsync</c> 首屏/登录页/重定向期间提前发 JSInterop 引发
/// <see cref="TaskCanceledException"/>，把导航、关页签、切换组织/账号三处的未保存提示合到一处处理。
/// </summary>
public sealed class PendingChangesGuard : IAsyncDisposable
{
    internal const string ModulePath = "/_content/ACLPlugins.Core/vue-components/helpers/pendingChanges.js";

    private readonly IJSRuntime _jsRuntime;
    private IJSObjectReference? _module;
    private bool _disposed;

    public PendingChangesGuard(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime ?? throw new ArgumentNullException(nameof(jsRuntime));
    }

    public async Task<bool> ConfirmLeaveAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed) return true;

        try
        {
            var module = _module;
            if (module == null)
            {
                module = await _jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);
                if (_disposed)
                {
                    await SafeDisposeModuleAsync(module);
                    return true;
                }
                _module = module;
            }

            return await module.InvokeAsync<bool>("confirmLeave", cancellationToken);
        }
        catch (JSDisconnectedException)
        {
            return true;
        }
        catch (TaskCanceledException)
        {
            return true;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        var module = _module;
        _module = null;
        if (module != null)
        {
            await SafeDisposeModuleAsync(module);
        }
    }

    private static async ValueTask SafeDisposeModuleAsync(IJSObjectReference module)
    {
        try
        {
            await module.DisposeAsync();
        }
        catch (JSDisconnectedException) { }
        catch (TaskCanceledException) { }
        catch (OperationCanceledException) { }
    }
}

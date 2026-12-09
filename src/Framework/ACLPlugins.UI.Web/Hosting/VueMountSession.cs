namespace ACLPlugins.Core.Hosting;

/// <summary>
/// 一个 Blazor 容器对应一份 Vue 挂载会话：
/// 同一身份不重复调用；同容器只更新 props；换容器先卸后挂；取消不提交状态。
/// </summary>
public sealed class VueMountSession : IAsyncDisposable
{
    private readonly IVueMountJs _js;
    private CancellationTokenSource _cts = new();
    private string? _containerId;
    private string? _pendingContainerId;
    private string? _identity;
    private bool _mounted;
    private bool _disposed;
    private int _generation;

    public VueMountSession(IVueMountJs js)
    {
        _js = js ?? throw new ArgumentNullException(nameof(js));
    }

    public VueMountSession(Microsoft.JSInterop.IJSRuntime js)
        : this(new JsRuntimeVueMountJs(js))
    {
    }

    public bool IsMounted => _mounted;
    public string? ContainerId => _containerId;
    public string? AppliedIdentity => _identity;

    public async Task<VueMountOutcome> ApplyAsync(VueMountRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_disposed)
            return VueMountOutcome.Aborted;
        if (_mounted && string.Equals(_identity, request.Identity, StringComparison.Ordinal))
            return VueMountOutcome.Unchanged;

        var displacedPending = _pendingContainerId;
        _pendingContainerId = request.ContainerId;
        var generation = Interlocked.Increment(ref _generation);
        RestartCancellation();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, cancellationToken);
        var token = linked.Token;

        if (displacedPending != null
            && displacedPending != request.ContainerId
            && displacedPending != _containerId)
        {
            try
            {
                await _js.UnmountAsync(displacedPending, CancellationToken.None);
            }
            catch (Exception)
            {
                // 被挤掉的 in-flight 容器：卸不掉也不能挡住本次 Apply。
            }
        }

        if (IsStale(generation))
            return VueMountOutcome.Aborted;

        if (_mounted && string.Equals(_containerId, request.ContainerId, StringComparison.Ordinal))
        {
            var updated = await _js.UpdatePropsAsync(request.ContainerId, request.Props, token);
            if (updated == VueMountJsResult.Aborted || IsStale(generation))
                return VueMountOutcome.Aborted;
            if (updated == VueMountJsResult.Completed)
            {
                Commit(request);
                return VueMountOutcome.PropsUpdated;
            }
        }
        else if (_mounted && _containerId != null)
        {
            var unmounted = await _js.UnmountAsync(_containerId, token);
            if (unmounted == VueMountJsResult.Aborted || IsStale(generation))
                return VueMountOutcome.Aborted;
            _mounted = false;
        }

        var loaded = await _js.LoadAsync(request.ContainerId, request.ScriptUrl, request.Props, token);
        if (loaded != VueMountJsResult.Completed || IsStale(generation) || _disposed)
            return VueMountOutcome.Aborted;

        Commit(request);
        return VueMountOutcome.Loaded;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;
        Interlocked.Increment(ref _generation);
        try { _cts.Cancel(); }
        catch (ObjectDisposedException) { }
        _cts.Dispose();

        foreach (var id in ContainerIdsToUnmount())
        {
            try
            {
                await _js.UnmountAsync(id, CancellationToken.None);
            }
            catch (Exception)
            {
                // 卸载是尽力而为：Blazor 连接已断或旧脚本缺函数时，Dispose 不能再抛。
            }
        }

        _mounted = false;
        _identity = null;
        _containerId = null;
        _pendingContainerId = null;
    }

    private IEnumerable<string> ContainerIdsToUnmount()
    {
        if (_containerId != null)
            yield return _containerId;
        if (_pendingContainerId != null && _pendingContainerId != _containerId)
            yield return _pendingContainerId;
    }

    private void Commit(VueMountRequest request)
    {
        _containerId = request.ContainerId;
        _pendingContainerId = request.ContainerId;
        _identity = request.Identity;
        _mounted = true;
    }

    private bool IsStale(int generation) => _disposed || generation != _generation;

    private void RestartCancellation()
    {
        try { _cts.Cancel(); }
        catch (ObjectDisposedException) { }
        _cts.Dispose();
        _cts = new CancellationTokenSource();
    }
}

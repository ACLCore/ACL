using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Runtime.Errors;
using ACLPlugins.Runtime.Routing.Extensions;
using ACLPlugins.Runtime.Services;
using ACLPlugins.Runtime.Services.Shell;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.PluginLoad.Tests;

public class AsyncValueTaskContractTests
{
    public interface IAsyncClockProbe
    {
        ValueTask<int> ReadScopeInstanceIdAsync();
        ValueTask PingValueTaskAsync();
    }

    private sealed class ScopedAsyncClockProbe(int instanceId, Action onDisposed) : IAsyncClockProbe, IDisposable
    {
        private bool _disposed;

        public async ValueTask<int> ReadScopeInstanceIdAsync()
        {
            await Task.Yield();
            ObjectDisposedException.ThrowIf(_disposed, this);
            return instanceId;
        }

        public async ValueTask PingValueTaskAsync()
        {
            await Task.Yield();
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        public void Dispose()
        {
            _disposed = true;
            onDisposed();
        }
    }

    private sealed class FixedShellHost(ShellContext shell) : IShellHost
    {
        public ShellContext ActiveShell => shell;
        public Task ReloadShellContextAsync() => Task.CompletedTask;
    }

    [Fact]
    public async Task ForwardShellScoped_IsolatesAndDisposesOperationScopes_ForValueTaskMethodsInBlazorCircuitMode()
    {
        var created = 0;
        var disposed = 0;

        var shellServices = new ServiceCollection();
        shellServices.AddScoped<IAsyncClockProbe>(_ =>
            new ScopedAsyncClockProbe(Interlocked.Increment(ref created), () => Interlocked.Increment(ref disposed)));
        using var shellRoot = shellServices.BuildServiceProvider();
        var shellContext = new ShellContext(shellRoot, new ApplicationPartManager(), Array.Empty<PluginInfo>());
        var shellHost = new FixedShellHost(shellContext);

        var hostServices = new ServiceCollection();
        hostServices.AddSingleton<IShellHost>(shellHost);
        hostServices.ForwardShellScoped<IAsyncClockProbe>();
        using var hostRoot = hostServices.BuildServiceProvider();

        // Blazor 页面会话模式（未经 ShellMiddleware.Bind(shareRequestScope: true)，IsRequest 为 false）
        using var circuitScope = hostRoot.CreateScope();
        var proxy = circuitScope.ServiceProvider.GetRequiredService<IAsyncClockProbe>();

        var id1 = await proxy.ReadScopeInstanceIdAsync();
        var id2 = await proxy.ReadScopeInstanceIdAsync();
        await proxy.PingValueTaskAsync();

        Assert.NotEqual(id1, id2);
        Assert.Equal(3, Volatile.Read(ref disposed));
    }

    [ApiRoute(BasePath = "/api/async-contract", Name = "AsyncContract")]
    public sealed class SampleAsyncEndpoint : ApiEndpoint
    {
        public static int VoidTaskSideEffects;
        public static int VoidValueTaskSideEffects;

        [ApiFunction(Route = "/void-task", Method = "POST", CheckPermission = false)]
        public async Task RunVoidTask()
        {
            await Task.Yield();
            Interlocked.Increment(ref VoidTaskSideEffects);
        }

        [ApiFunction(Route = "/void-valuetask", Method = "POST", CheckPermission = false)]
        public async ValueTask RunVoidValueTask()
        {
            await Task.Yield();
            Interlocked.Increment(ref VoidValueTaskSideEffects);
        }

        [ApiFunction(Route = "/valuetask-result", Method = "GET", CheckPermission = false)]
        public async ValueTask<string> GetValueTaskResult()
        {
            await Task.Yield();
            return "valuetask-payload";
        }
    }

    [Fact]
    public async Task ServiceExecutor_AwaitsValueTaskAndVoidTask_WithoutLeakingVoidTaskResultOrUnawaitedStruct()
    {
        SampleAsyncEndpoint.VoidTaskSideEffects = 0;
        SampleAsyncEndpoint.VoidValueTaskSideEffects = 0;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClientErrorMapper, DefaultClientErrorMapper>();
        services.AddAclPluginRouting();
        using var provider = services.BuildServiceProvider();

        var router = provider.GetRequiredService<IServiceRouter>();
        foreach (var route in PluginRouteScanner.ScanAssembly(typeof(SampleAsyncEndpoint).Assembly, "async-contract")
                     .Where(r => r.ServiceType == typeof(SampleAsyncEndpoint)))
        {
            router.RegisterService(route);
        }

        var executor = provider.GetRequiredService<IServiceExecutor>();

        var voidTaskResp = await executor.ExecuteAsync(
            new ServiceRequest { UriPath = "/api/async-contract/void-task", HttpMethod = "POST" }, provider);
        Assert.True(voidTaskResp.IsSuccess);
        Assert.Equal(1, SampleAsyncEndpoint.VoidTaskSideEffects);
        Assert.DoesNotContain("VoidTaskResult", voidTaskResp.GetType().FullName ?? string.Empty);

        var voidVtResp = await executor.ExecuteAsync(
            new ServiceRequest { UriPath = "/api/async-contract/void-valuetask", HttpMethod = "POST" }, provider);
        Assert.True(voidVtResp.IsSuccess);
        Assert.Equal(1, SampleAsyncEndpoint.VoidValueTaskSideEffects);
        Assert.DoesNotContain("ValueTask", voidVtResp.GetType().FullName ?? string.Empty);

        var vtResultResp = await executor.ExecuteAsync(
            new ServiceRequest { UriPath = "/api/async-contract/valuetask-result", HttpMethod = "GET" }, provider);
        var typed = Assert.IsType<ApiResponse<string>>(vtResultResp);
        Assert.True(typed.IsSuccess);
        Assert.Equal("valuetask-payload", typed.Data);
    }
}

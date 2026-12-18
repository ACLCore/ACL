using ACLPlugins.Runtime.Services;
using ACLPlugins.Runtime.Services.Shell;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.PluginLoad.Tests;

public class BlazorShellPropertyActivatorTests
{
    public interface IPluginOnlyService
    {
        Task<Guid> GetOperationScopeIdAsync();
    }

    public sealed class ScopeToken
    {
        public Guid Id { get; } = Guid.NewGuid();
    }

    private sealed class PluginOnlyService(ScopeToken token) : IPluginOnlyService
    {
        public async Task<Guid> GetOperationScopeIdAsync()
        {
            await Task.Yield();
            return token.Id;
        }
    }

    public sealed class PluginConcreteState
    {
        public string Tag { get; } = "from-shell";
    }

    private sealed class FixedShellHost(ShellContext shell) : IShellHost
    {
        public ShellContext ActiveShell => shell;
        public Task ReloadShellContextAsync() => Task.CompletedTask;
    }

    public sealed class PluginProbeComponent : ComponentBase
    {
        [Inject]
        public IPluginOnlyService PluginSvc { get; set; } = default!;

        [Inject]
        public PluginConcreteState ConcreteState { get; set; } = default!;

        [Inject(Key = "region")]
        public string Region { get; set; } = string.Empty;

        [Inject]
        public IServiceProvider Services { get; set; } = default!;

        public Guid FirstCallScopeId { get; private set; }
        public Guid SecondCallScopeId { get; private set; }
        public bool CompositeResolvedBoth { get; private set; }

        protected override async Task OnInitializedAsync()
        {
            var ids = await Task.WhenAll(
                PluginSvc.GetOperationScopeIdAsync(),
                PluginSvc.GetOperationScopeIdAsync());
            FirstCallScopeId = ids[0];
            SecondCallScopeId = ids[1];

            CompositeResolvedBoth =
                Services.GetService<IPluginOnlyService>() != null &&
                Services.GetService<ILoggerFactory>() != null;
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.AddContent(0, $"{Region}|{ConcreteState.Tag}|{FirstCallScopeId != SecondCallScopeId}|{CompositeResolvedBoth}");
        }
    }

    [Fact]
    public async Task Net11_BlazorRenderer_InjectsShellServicesAndHostKeyedServices_WithoutWrappingContainer()
    {
        var shellServices = new ServiceCollection();
        shellServices.AddScoped<ScopeToken>();
        shellServices.AddScoped<IPluginOnlyService, PluginOnlyService>();
        shellServices.AddScoped<PluginConcreteState>();
        using var shellProvider = shellServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var shellContext = new ShellContext(
            shellProvider,
            new ApplicationPartManager(),
            Array.Empty<PluginInfo>());

        var hostServices = new ServiceCollection();
        hostServices.AddLogging();
        hostServices.AddSingleton<IShellHost>(new FixedShellHost(shellContext));
        hostServices.AddShellServiceForwarding();
        hostServices.AddKeyedSingleton<string>("region", "cn-south");

        await using var hostRoot = hostServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = hostRoot.GetRequiredService<IServiceScopeFactory>().CreateScope();

        // 标准容器的 KeyedService 保持原生可用
        Assert.Equal("cn-south", scope.ServiceProvider.GetRequiredKeyedService<string>("region"));

        var loggerFactory = scope.ServiceProvider.GetRequiredService<ILoggerFactory>();
        await using var htmlRenderer = new HtmlRenderer(scope.ServiceProvider, loggerFactory);

        var html = await htmlRenderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await htmlRenderer.RenderComponentAsync<PluginProbeComponent>();
            return output.ToHtmlString();
        });

        Assert.Equal("cn-south|from-shell|True|True", html);
    }

    public abstract class BaseWithPrivateProvider : ComponentBase
    {
        [Inject]
        private IServiceProvider ServiceProvider { get; set; } = default!;

        protected IServiceProvider BaseProvider => ServiceProvider;
    }

    public sealed class DerivedWithShadowingPublicProvider : BaseWithPrivateProvider
    {
        [Inject]
        public IServiceProvider? ServiceProvider { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.AddContent(0, $"{BaseProvider != null}|{ServiceProvider != null}");
        }
    }

    [Fact]
    public async Task Net11_BlazorRenderer_InjectsBothBasePrivateAndDerivedShadowingPropertiesOfSameName()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddLogging();
        hostServices.AddShellServiceForwarding();

        await using var hostRoot = hostServices.BuildServiceProvider();
        using var scope = hostRoot.CreateScope();

        await using var htmlRenderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        var html = await htmlRenderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await htmlRenderer.RenderComponentAsync<DerivedWithShadowingPublicProvider>();
            return output.ToHtmlString();
        });

        Assert.Equal("True|True", html);
    }

    public sealed class PlaceholderShadowProbeComponent : ComponentBase
    {
        [Inject]
        public ACLPlugins.Security.IPermissionCatalog Permissions { get; set; } = default!;

        [Inject]
        public ACLPlugins.Abstractions.Routing.IServiceRouter Router { get; set; } = default!;

        [Inject]
        public IEnumerable<IPluginOnlyService> Contributors { get; set; } = default!;

        private int _permCount;

        protected override async Task OnInitializedAsync()
        {
            _permCount = (await Permissions.GetTreeAsync()).Count;
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            var hasRoute = Router.RouteByUri("/api/shell-probe/ping", "GET").Found;
            var contribCount = Contributors.Count();
            builder.AddContent(0, $"{_permCount}|{hasRoute}|{contribCount}");
        }
    }

    private sealed class SamplePermissionCatalog : ACLPlugins.Security.IPermissionCatalog
    {
        private static readonly IReadOnlyList<ACLPlugins.Security.PermissionCatalogNode> Items =
            [new() { Key = "Probe.Read", Title = "探针读取", Code = "Probe.Read", Type = "Action" }];

        public Task<IReadOnlyList<ACLPlugins.Security.PermissionCatalogNode>> GetTreeAsync()
            => Task.FromResult(Items);
    }

    [Fact]
    public async Task Net11_BlazorRenderer_PrefersShellOverHostPlaceholdersAndEmptyEnumerables()
    {
        var shellRouter = new ACLPlugins.Runtime.Routing.Services.DefaultServiceRouter(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ACLPlugins.Runtime.Routing.Services.DefaultServiceRouter>.Instance);
        shellRouter.RegisterService(new ACLPlugins.Abstractions.Routing.ApiFunctionInfo
        {
            ServiceName = "Probe",
            MethodName = "Ping",
            FullPath = "/api/shell-probe/ping",
            HttpMethod = "GET",
            PluginId = "probe"
        });

        var shellServices = new ServiceCollection();
        shellServices.AddScoped<ScopeToken>();
        shellServices.AddScoped<IPluginOnlyService, PluginOnlyService>();
        shellServices.AddSingleton<ACLPlugins.Security.IPermissionCatalog>(new SamplePermissionCatalog());
        shellServices.AddSingleton<ACLPlugins.Abstractions.Routing.IServiceRouter>(shellRouter);
        using var shellProvider = shellServices.BuildServiceProvider();

        var shellContext = new ShellContext(
            shellProvider,
            new ApplicationPartManager(),
            Array.Empty<PluginInfo>());

        var hostServices = new ServiceCollection();
        hostServices.AddLogging();
        hostServices.AddSingleton<ACLPlugins.Security.IPermissionCatalog, ACLPlugins.Runtime.Security.EmptyPermissionCatalog>();
        hostServices.AddSingleton<ACLPlugins.Abstractions.Routing.IServiceRouter>(
            new ACLPlugins.Runtime.Routing.Services.DefaultServiceRouter(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ACLPlugins.Runtime.Routing.Services.DefaultServiceRouter>.Instance));
        hostServices.AddSingleton<IShellHost>(new FixedShellHost(shellContext));
        hostServices.AddShellServiceForwarding();

        await using var hostRoot = hostServices.BuildServiceProvider();
        using var scope = hostRoot.CreateScope();

        await using var htmlRenderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        var html = await htmlRenderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await htmlRenderer.RenderComponentAsync<PlaceholderShadowProbeComponent>();
            return output.ToHtmlString();
        });

        Assert.Equal("1|True|1", html);
    }

    public sealed class DisposedScopeProbeComponent : ComponentBase
    {
        [Inject]
        public IServiceProvider Services { get; set; } = default!;

        [Parameter]
        public Action<IServiceProvider>? OnCaptured { get; set; }

        protected override void OnInitialized() => OnCaptured?.Invoke(Services);
    }

    [Fact]
    public async Task Net11_AppComponentServiceProvider_PreservesObjectDisposedExceptionAfterScopeDisposed()
    {
        var shellServices = new ServiceCollection();
        shellServices.AddScoped<ScopeToken>();
        using var shellProvider = shellServices.BuildServiceProvider();
        var shellContext = new ShellContext(shellProvider, new ApplicationPartManager(), Array.Empty<PluginInfo>());

        var hostServices = new ServiceCollection();
        hostServices.AddLogging();
        hostServices.AddSingleton<IShellHost>(new FixedShellHost(shellContext));
        hostServices.AddShellServiceForwarding();

        await using var hostRoot = hostServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        IServiceProvider? captured = null;

        await using (var scope = hostRoot.CreateAsyncScope())
        {
            await using var htmlRenderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
            await htmlRenderer.Dispatcher.InvokeAsync(async () =>
            {
                var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(DisposedScopeProbeComponent.OnCaptured)] = (Action<IServiceProvider>)(sp => captured = sp)
                });
                _ = (await htmlRenderer.RenderComponentAsync<DisposedScopeProbeComponent>(parameters)).ToHtmlString();
            });
        }

        Assert.NotNull(captured);
        Assert.Throws<ObjectDisposedException>(() => captured!.GetService<ILoggerFactory>());
    }
}

using System.Runtime.CompilerServices;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Runtime.Errors;
using ACLPlugins.Runtime.Routing.Extensions;
using ACLPlugins.Runtime.Routing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ACLPlugins.PluginLoad.Tests;

public class ServiceRouterBoundedCacheTests
{
    [ApiRoute(BasePath = "/api/router-test", Name = "RouterTest")]
    public sealed class SampleParamEndpoint : ApiEndpoint
    {
        [ApiFunction(Route = "/ping", Method = "GET", CheckPermission = false)]
        public ApiResponse<string> Ping() => Ok("pong");

        [ApiFunction(Route = "/items/{ownerType}/{itemCode}", Method = "GET", CheckPermission = false)]
        public ApiResponse<string> GetItem(string ownerType, string itemCode)
            => Ok($"{ownerType}:{itemCode}");
    }

    [Fact]
    public async Task RouteByUri_ExtractsCasePreservingUnescapedPathParameters_AndExecutorReusesThem()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClientErrorMapper, DefaultClientErrorMapper>();
        services.AddAclPluginRouting();
        using var provider = services.BuildServiceProvider();

        var router = provider.GetRequiredService<IServiceRouter>();
        foreach (var route in PluginRouteScanner.ScanAssembly(typeof(SampleParamEndpoint).Assembly, "router-test"))
        {
            router.RegisterService(route);
        }

        var routeResult = router.RouteByUri("/api/router-test/items/MItem/%E8%AE%BE%E5%A4%87-A", "GET");

        Assert.True(routeResult.Found);
        Assert.NotNull(routeResult.PathParameters);
        Assert.Equal("MItem", routeResult.PathParameters!["ownerType"]);
        Assert.Equal("设备-A", routeResult.PathParameters["itemCode"]);

        var executor = provider.GetRequiredService<IServiceExecutor>();
        var response = await executor.ExecuteAsync(new ServiceRequest
        {
            UriPath = "/api/router-test/items/MItem/%E8%AE%BE%E5%A4%87-A",
            HttpMethod = "GET",
            Route = routeResult
        }, provider);

        var typed = Assert.IsType<ApiResponse<string>>(response);
        Assert.True(typed.IsSuccess);
        Assert.Equal("MItem:设备-A", typed.Data);
    }

    [Fact]
    public void RouteByUri_StaticRoute_PopulatesEmptyPathParameters_AndLiteralBracesBindAsTemplateParameter()
    {
        var router = new DefaultServiceRouter(NullLogger<DefaultServiceRouter>.Instance);
        router.RegisterService(new ApiFunctionInfo
        {
            ServiceName = "RouterTest",
            MethodName = "Ping",
            FullPath = "/api/router-test/ping",
            HttpMethod = "GET",
            PluginId = "core"
        });
        router.RegisterService(new ApiFunctionInfo
        {
            ServiceName = "RouterTest",
            MethodName = "ById",
            FullPath = "/api/router-test/by-id/{id}",
            HttpMethod = "GET",
            PluginId = "core"
        });

        var staticResult = router.RouteByUri("/api/router-test/ping", "GET");
        Assert.True(staticResult.Found);
        Assert.NotNull(staticResult.PathParameters);
        Assert.Empty(staticResult.PathParameters!);

        var braceParamResult = router.RouteByUri("/api/router-test/by-id/%7Bid%7D", "GET");
        Assert.True(braceParamResult.Found);
        Assert.NotNull(braceParamResult.PathParameters);
        Assert.Equal("{id}", braceParamResult.PathParameters!["id"]);
    }

    [Fact]
    public async Task PluginRoutingMiddleware_DecodesPercentEncodedPathOnce_PreservingLiteralPercent25()
    {
        var accessor = new Microsoft.AspNetCore.Http.HttpContextAccessor();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<Microsoft.AspNetCore.Http.IHttpContextAccessor>(accessor);
        services.AddSingleton<IClientErrorMapper, DefaultClientErrorMapper>();
        services.AddAclPluginRouting();
        using var provider = services.BuildServiceProvider();

        var router = provider.GetRequiredService<IServiceRouter>();
        foreach (var route in PluginRouteScanner.ScanAssembly(typeof(SampleParamEndpoint).Assembly, "router-test"))
            router.RegisterService(route);

        var middleware = new ACLPlugins.Runtime.Routing.Middlewares.PluginRoutingMiddleware(
            _ => Task.CompletedTask,
            NullLogger<ACLPlugins.Runtime.Routing.Middlewares.PluginRoutingMiddleware>.Instance,
            router,
            provider.GetRequiredService<IServiceExecutor>());

        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestServices = provider };
        accessor.HttpContext = context;
        // 模拟 Kestrel：RawTarget 保留线上的 %2541，而 Request.Path 已预先解码过一次变为 %41
        context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestFeature>()!.RawTarget =
            "/api/router-test/items/MItem/100%2541B?extra=1";
        context.Request.Path = "/api/router-test/items/MItem/100%41B";
        context.Request.Method = "GET";
        context.Response.Body = new MemoryStream();
        context.User = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, "alice")], "Test"));

        await middleware.InvokeAsync(context);

        Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status200OK, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        var json = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.Contains("MItem:100%41B", json);
    }

    [Fact]
    public void RouteByUri_DoesNotRetainParameterizedRouteResultsInUnboundedCache()
    {
        var router = new DefaultServiceRouter(NullLogger<DefaultServiceRouter>.Instance);
        router.RegisterService(new ApiFunctionInfo
        {
            ServiceName = "Attachments",
            MethodName = "Download",
            FullPath = "/api/attachments/file/{id}",
            HttpMethod = "GET",
            PluginId = "core"
        });

        var weakResult = RouteTransientParameterizedUrl(router);

        for (var i = 0; i < 5 && weakResult.IsAlive; i++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }

        Assert.False(weakResult.IsAlive,
            "动态路径参数路由的匹配结果被路由器长期持有，随不同请求 ID 无限累积内存。");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RouteTransientParameterizedUrl(IServiceRouter router)
    {
        var result = router.RouteByUri($"/api/attachments/file/{Guid.NewGuid():N}", "GET");
        Assert.True(result.Found);
        return new WeakReference(result);
    }
}

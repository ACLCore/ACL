using System.Net;
using System.Text.Json.Nodes;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Localization;
using ACLPlugins.Runtime.Extensions;
using ACLPlugins.Runtime.Routing.Extensions;
using ACLPlugins.Runtime.Services;
using ACLPlugins.Runtime.Services.Shell;
using ACLPlugins.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.PluginLoad.Tests;

public class HttpPipelineShortCircuitAndCultureTests
{
    private sealed class StubShellHost(ShellContext shell) : IShellHost
    {
        public ShellContext ActiveShell => shell;
        public Task ReloadShellContextAsync() => Task.CompletedTask;
    }

    private sealed class TrackingScopedSiteSettings(Action onRead, Action onDispose) : ISiteSettingsService, IDisposable
    {
        public Task<T> GetAsync<T>() where T : class, new() => Task.FromResult(new T());
        public Task UpdateAsync<T>(T settings) where T : class => Task.CompletedTask;

        public Task<JsonObject?> GetSectionAsync(string sectionName)
        {
            onRead();
            return Task.FromResult<JsonObject?>(new JsonObject { ["DefaultLanguage"] = "en-US" });
        }

        public Task UpdateSectionAsync(string sectionName, JsonObject? section) => Task.CompletedTask;
        public void Dispose() => onDispose();
    }

    [Fact]
    public async Task SiteDefaultCultureProvider_CreatesAndDisposesScope_WhenFallingBackToActiveShell()
    {
        var reads = 0;
        var disposed = 0;

        var shellServices = new ServiceCollection();
        shellServices.AddScoped<ISiteSettingsService>(_ =>
            new TrackingScopedSiteSettings(() => Interlocked.Increment(ref reads), () => Interlocked.Increment(ref disposed)));
        using var shellProvider = shellServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var shellContext = new ShellContext(
            serviceProvider: shellProvider,
            applicationPartManager: new ApplicationPartManager(),
            loadedPlugins: Array.Empty<PluginInfo>());

        var hostServices = new ServiceCollection()
            .AddSingleton<IShellHost>(new StubShellHost(shellContext))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var httpContext = new DefaultHttpContext { RequestServices = hostServices };
        var provider = new SiteDefaultCultureProvider();

        var cultureResult = await provider.DetermineProviderCultureResult(httpContext);

        Assert.NotNull(cultureResult);
        Assert.Contains(cultureResult!.UICultures, c => string.Equals(c.Value, "en-US", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, reads);
        Assert.Equal(1, disposed);
    }

    private sealed class RazorFallbackProbeApp : Microsoft.AspNetCore.Components.ComponentBase
    {
    }

    [ApiRoute(BasePath = "/api/data-sources/{key}", Name = "DataSourceProbe")]
    public sealed class DataSourceProbeEndpoint : ApiEndpoint
    {
        [ApiFunction(Route = "/query", Method = "POST", CheckPermission = false)]
        public ApiResponse<string> Query(string key) => Ok($"queried:{key}");
    }

    [ApiRoute(BasePath = "/api/pipeline-probe", Name = "PipelineProbe")]
    public sealed class PipelineProbeEndpoint : ApiEndpoint
    {
        [ApiFunction(Route = "/ping", Method = "GET", CheckPermission = false)]
        public ApiResponse<string> Ping() => Ok("pong");

        [ApiFunction(Route = "/shared-verb", Method = "POST", AllowAnonymous = true)]
        public ApiResponse<string> PostOnSharedVerbPath() => Ok("plugin-post-ok");
    }

    private sealed class CountingUserService(Action onStampCheck) : IUserService
    {
        public Task<bool> ValidateSecurityStampAndExpiryAsync(string userCode, string tokenSecurityStamp)
        {
            onStampCheck();
            return Task.FromResult(tokenSecurityStamp == "valid-stamp");
        }

        public Task<IUser?> GetByIdAsync(long id) => Task.FromResult<IUser?>(null);
        public Task<IUser?> GetByUserCodeAsync(string userCode) => Task.FromResult<IUser?>(null);
        public Task<IUser?> GetByEmailAsync(string email) => Task.FromResult<IUser?>(null);
        public Task<IUser?> GetByLoginAsync(string loginProvider, string providerKey) => Task.FromResult<IUser?>(null);
        public string HashPassword(string plainPassword) => plainPassword;
        public Task<ApiResponse<IUser>> CreateUserAsync(IUser user, string plainPassword) => throw new NotSupportedException();
        public Task<ApiResponse<bool>> UpdateUserAsync(IUser user) => throw new NotSupportedException();
        public Task<ApiResponse<bool>> ChangePasswordAsync(string userCode, string oldPassword, string newPassword) => throw new NotSupportedException();
        public Task<ApiResponse<bool>> ResetPasswordAsync(string userCode, string newPassword) => throw new NotSupportedException();
        public Task<ApiResponse<bool>> ResetPasswordAsync(string userCode, string newPassword, bool mustChangePassword) => throw new NotSupportedException();
        public Task<ApiResponse<bool>> UnlockAsync(string userCode) => throw new NotSupportedException();
        public Task<ApiResponse<string>> RefreshSecurityStampAsync(string userCode) => throw new NotSupportedException();
        public Task<ApiResponse<bool>> SetExpirationAsync(string userCode, DateTime? expireTime) => throw new NotSupportedException();
        public Task<ApiResponse<bool>> AddLoginAsync(long userId, string loginProvider, string providerKey, string? displayName) => throw new NotSupportedException();
        public Task<ApiResponse<bool>> RemoveLoginAsync(long userId, string loginProvider, string providerKey) => throw new NotSupportedException();
        public Task<List<UserLoginInfo>> GetLoginsAsync(long userId) => Task.FromResult(new List<UserLoginInfo>());
    }

    private sealed class StubUser : IUser
    {
        public long Id { get; set; } = 1;
        public string UserCode { get; set; } = "alice";
        public string? UserName { get; set; } = "Alice";
        public string? Email { get; set; }
        public bool IsEnabled { get; set; } = true;
        public bool IsAdmin { get; set; } = true;
        public string? SecurityStamp { get; set; } = "valid-stamp";
        public DateTime? ExpireTime { get; set; }
    }

    [Fact]
    public async Task StaticAssetsAndPublicEndpoints_SkipCultureAndAuthDatabaseChecks_WhilePluginApisStillValidate()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"acl_pipe_test_{Guid.NewGuid():N}");
        var pluginsDir = Path.Combine(tempRoot, "plugins");
        var probeModDir = Path.Combine(pluginsDir, "PluginLoad.Probe");
        Directory.CreateDirectory(Path.Combine(probeModDir, "wwwroot"));
        var tfm = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Name;
        var probeDllSrc = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "ProbePlugin", "bin", "Debug", tfm, "ACLPlugins.PluginLoad.Probe.dll"));
        File.Copy(probeDllSrc, Path.Combine(probeModDir, "ACLPlugins.PluginLoad.Probe.dll"));
        await File.WriteAllTextAsync(Path.Combine(probeModDir, "wwwroot", "widget.js"), "window.__demo=1;");

        var dbFile = Path.Combine(tempRoot, "pipe.sqlite");
        var dbHits = 0;

        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Production"
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = "UnitTestJwtSecretKey_AtLeast32Bytes_2026!",
                ["IdGenerator:WorkerId"] = "0",
                ["AclRuntime:EnableWatcher"] = "false",
                ["AclRuntime:PluginsPath"] = pluginsDir,
                ["ConnectionConfigs:0:ConfigId"] = "DefaultConnection",
                ["ConnectionConfigs:0:DbType"] = "Sqlite",
                ["ConnectionConfigs:0:ConnectionString"] = $"DataSource={dbFile}",
                ["ConnectionConfigs:0:IsAutoCloseConnection"] = "true"
            });

            builder.Services.AddAclRuntime(builder.Configuration);
            builder.Services.AddRazorComponents().AddInteractiveServerComponents();
            builder.Services.AddScoped<ISiteSettingsService>(_ =>
                new TrackingScopedSiteSettings(() => Interlocked.Increment(ref dbHits), () => { }));
            builder.Services.AddScoped<IUserService>(_ =>
                new CountingUserService(() => Interlocked.Increment(ref dbHits)));

            await using var app = builder.Build();
            await app.UseAclRuntimeAsync();
            app.UseAntiforgery();

            var shellRouter = app.Services.GetRequiredService<IShellHost>().ActiveShell!.ServiceProvider.GetRequiredService<IServiceRouter>();
            foreach (var r in PluginRouteScanner.ScanAssembly(typeof(PipelineProbeEndpoint).Assembly, "probe")
                         .Where(r => r.ServiceType == typeof(PipelineProbeEndpoint) || r.ServiceType == typeof(DataSourceProbeEndpoint)))
            {
                shellRouter.RegisterService(r);
            }

            app.MapRazorComponents<RazorFallbackProbeApp>().AddInteractiveServerRenderMode();
            app.MapGet("/healthz", () => Results.Ok(new { status = "ok" })).AllowAnonymous().ShortCircuit();
            app.MapGet("/api/icons/fluent.json", () => Results.Ok(new { prefix = "fluent" })).AllowAnonymous().ShortCircuit();
            app.MapGet("/host-anonymous-default", () => Results.Ok("default-pipeline")).AllowAnonymous();
            app.MapGet("/api/pipeline-probe/shared-verb", () => Results.Ok("host-get-ok")).AllowAnonymous();

            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            var jwt = app.Services.GetRequiredService<IJwtTokenService>()
                .GenerateToken(new StubUser(), ["admin"], "ORG1", "ENT1");

            using var client = new HttpClient { BaseAddress = new Uri(address) };
            client.DefaultRequestHeaders.Add("Cookie", $"{JwtAuthDefaults.AccessTokenCookieName}={jwt}");

            // 1. 插件静态文件与使用原生 ShortCircuit 的接口直接返回，不查库
            Interlocked.Exchange(ref dbHits, 0);
            var staticResp = await client.GetAsync("/_content/ACLPlugins.PluginLoad.Probe/widget.js");
            var afterStatic = Volatile.Read(ref dbHits);
            var healthResp = await client.GetAsync("/healthz");
            var afterHealth = Volatile.Read(ref dbHits);
            var iconResp = await client.GetAsync("/api/icons/fluent.json");
            var afterIcon = Volatile.Read(ref dbHits);

            Assert.Equal(HttpStatusCode.OK, staticResp.StatusCode);
            Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
            Assert.Equal(HttpStatusCode.OK, iconResp.StatusCode);
            Assert.True(afterIcon == 0, $"Expected 0 dbHits, got static={afterStatic}, health={afterHealth - afterStatic}, icon={afterIcon - afterHealth}");

            // 2. 普通接口默认走完整平直管道
            Interlocked.Exchange(ref dbHits, 0);
            var defaultAnonResp = await client.GetAsync("/host-anonymous-default");
            Assert.Equal(HttpStatusCode.OK, defaultAnonResp.StatusCode);
            Assert.True(Volatile.Read(ref dbHits) >= 1);

            // 3. 即使启用了 MapRazorComponents，插件的 POST /api/... 路由也正常命中，不会返回 405
            Interlocked.Exchange(ref dbHits, 0);
            var apiResp = await client.GetAsync("/api/pipeline-probe/ping");
            Assert.Equal(HttpStatusCode.OK, apiResp.StatusCode);
            Assert.True(Volatile.Read(ref dbHits) >= 2);

            var dsQueryResp = await client.PostAsync(
                "/api/data-sources/PrintEngine/query",
                new StringContent("{\"purpose\":\"Candidate\",\"parameters\":{},\"keyword\":\"\",\"pageIndex\":1,\"pageSize\":20}", System.Text.Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.OK, dsQueryResp.StatusCode);
            Assert.Contains("queried:PrintEngine", await dsQueryResp.Content.ReadAsStringAsync());

            var sharedPostResp = await client.PostAsync("/api/pipeline-probe/shared-verb", new StringContent("{}"));
            Assert.Equal(HttpStatusCode.OK, sharedPostResp.StatusCode);
            Assert.Contains("plugin-post-ok", await sharedPostResp.Content.ReadAsStringAsync());

            await app.StopAsync();
        }
        finally
        {
            try { Directory.Delete(tempRoot, true); } catch { }
        }
    }
}

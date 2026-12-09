using ACLPlugins.Host.Components;
using ACLPlugins.Host.Extensions;
using ACLPlugins.Host.Services;
using ACLPlugins.Redis;
using ACLPlugins.Runtime.Extensions;
using ACLPlugins.Runtime.Services;
using Microsoft.AspNetCore.Routing;
using ACLPlugins.Security;
using Microsoft.FluentUI.AspNetCore.Components;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.ConfigureFileUploadLimits();

// 配置 Serilog 日志（统一读取单配置文件 Configuration/serilog.json）
builder.Configuration
    .AddJsonFile("serilog.json", optional: true, reloadOnChange: true)
    .AddJsonFile(Path.Combine("Configuration", "serilog.json"), optional: true, reloadOnChange: true);
builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext();
});

// 1. 注册 ACL 运行时（一键注入通用网关、插件系统、动态编译与事件总线）
builder.Services.AddAclRuntime(builder.Configuration);
builder.Services.AddAclRedis(builder.Configuration);

// 1.1 Host Blazor 需要的插件契约：集中显式转发到 Host DI（见 HostShellForwardingExtensions）
builder.Services.AddHostShellForwarding();

// 2. 注册 Blazor UI 相关服务
builder.Services.AddHttpClient();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options => options.DetailedErrors = builder.Environment.IsDevelopment());
builder.Services.AddBlazorPrincipalAccessor();
builder.Services.AddFluentUIComponents();
builder.Services.AddScoped<ACLPlugins.UI.Definition.Services.IAppNotificationService, ACLPlugins.UI.Definition.Services.AppNotificationService>();
builder.Services.AddScoped<ACLPlugins.Core.Components.IAclDrawerService, ACLPlugins.Core.Components.AclDrawerService>();
builder.Services.AddScoped<TagsViewService>();
builder.Services.AddScoped<SidebarStateService>();
builder.Services.AddScoped<PendingChangesGuard>();
builder.Services.AddScoped<ACLPlugins.Notifications.Abstractions.InAppUnreadSignal>();

// 2. 反向代理：从 X-Forwarded-For / X-Forwarded-Proto 取真实客户端 IP（登录日志要用）。
//    只信任本机和配置里列出的代理（ForwardedHeaders:KnownProxies / KnownNetworks），防止客户端自己伪造头。
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                       | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    foreach (var ip in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
        if (System.Net.IPAddress.TryParse(ip, out var addr)) o.KnownProxies.Add(addr);
    foreach (var net in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
        if (System.Net.IPNetwork.TryParse(net, out var n)) o.KnownIPNetworks.Add(n);
});

var app = builder.Build();

app.UseForwardedHeaders();

// 3. 启用 ACL 运行时管道与插件生命周期
await app.UseAclRuntimeAsync(errorPagePath: app.Environment.IsDevelopment() ? null : "/Error");

// 4. 配置 HTTP 请求与 Blazor 管道
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

var pluginsDir = app.Services.GetRequiredService<IPluginFileService>().PluginsDir;
app.UsePluginStaticAssets(pluginsDir);

app.UseAntiforgery();
app.MapStaticAssets();

var pluginManager = app.Services.GetRequiredService<PluginManager>();
var activePluginAssemblies = pluginManager.GetActivePlugins().Where(p => p.PluginAssembly != null).Select(p => p.PluginAssembly!).ToArray();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(activePluginAssemblies);

// 启动时的路由表只含当时已加载的插件。之后热加载的插件页面要能路由，
// 得在每次插件重载后按当前插件重建，见 RazorComponentEndpointRefresher。
app.Services.GetRequiredService<RazorComponentEndpointRefresher>().Attach(app.Services.GetRequiredService<IEnumerable<EndpointDataSource>>(), app.Logger);

app.MapControllers();
app.MapLocalIconify();
app.MapGet("/healthz", (ACLPlugins.Runtime.Services.Shell.IShellHost shellHost) =>
    shellHost.ActiveShell != null
        ? Results.Ok(new { status = "ok" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

app.Lifetime.ApplicationStarted.Register(() =>
{
    var server = app.Services.GetService<Microsoft.AspNetCore.Hosting.Server.IServer>();
    var addressesFeature = server?.Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>();
    var urls = string.Join(", ", addressesFeature?.Addresses ?? []);

    Log.Information(@"
===================================================================
  🚀 ACLPlugins.Host 启动成功！
  📌 监听地址:  {Urls}
  🌐 运行环境:  {Environment}
  📂 App_Data:  {AppDataPath}
  🔧 运行时:    {FrameworkDescription} ({DotNetVersion})
===================================================================",
        urls,
        app.Environment.EnvironmentName,
        Path.Combine(app.Environment.ContentRootPath, "App_Data"),
        System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
        Environment.Version);
});

app.Run();

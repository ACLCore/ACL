using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using Serilog;
using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Events;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Core;
using ACLPlugins.Core.Framework.Json;
using ACLPlugins.Core.Localization;
using ACLPlugins.Data;
using ACLPlugins.Commands;
using ACLPlugins.Runtime.Commands;
using ACLPlugins.Runtime.Options;
using ACLPlugins.Runtime.Routing.Extensions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Runtime.Security;
using ACLPlugins.Runtime.Services;
using ACLPlugins.Security;
using ACLPlugins.Runtime.Services.EventBus;
using ACLPlugins.Runtime.Services.Shell;

namespace ACLPlugins.Runtime.Extensions
{
    public static class AclRuntimeExtensions
    {
        public static IServiceCollection AddAclRuntime(
            this IServiceCollection services,
            IConfiguration configuration,
            Action<AclRuntimeOptions>? configureOptions = null)
        {
            services.PluginServicesBuilder();
            var options = new AclRuntimeOptions();
            configuration.GetSection("AclRuntime").Bind(options);
            configureOptions?.Invoke(options);
            services.AddSingleton(options);
            services.AddSingleton(configuration);
            services.AddLogging();

            // 1. Web API 与 JSON 格式化配置
            services.AddControllers()
                .AddApplicationPart(typeof(AclRuntimeExtensions).Assembly)
                .AddJsonOptions(opt =>
                {
                    // 复用全局配置，确保与插件路由中间件完全一致
                    var shared = AclJsonDefaults.Options;
                    opt.JsonSerializerOptions.PropertyNameCaseInsensitive = shared.PropertyNameCaseInsensitive;
                    opt.JsonSerializerOptions.PropertyNamingPolicy = shared.PropertyNamingPolicy;
                    opt.JsonSerializerOptions.NumberHandling = shared.NumberHandling;
                    opt.JsonSerializerOptions.DefaultIgnoreCondition = shared.DefaultIgnoreCondition;
                    opt.JsonSerializerOptions.Encoder = shared.Encoder;
                    foreach (var c in shared.Converters)
                        opt.JsonSerializerOptions.Converters.Add(c);
                });

            // 2. Commands & Core Framework
            services.AddShellServiceForwarding();
            services.AddScoped<ACLPlugins.Commands.ICommandDispatcher>(sp =>
            {
                var shellHolder = sp.GetRequiredService<ShellScopeHolder>();
                return HostCommandDispatcher.Create(sp, () => shellHolder.Services);
            });

            // 3. MVC Dynamic Plugins & Modular DI
            services.AddSingleton<MyActionDescriptorChangeProvider>();
            services.AddSingleton<IActionDescriptorChangeProvider>(sp => sp.GetRequiredService<MyActionDescriptorChangeProvider>());
            services.AddSingleton<RazorComponentEndpointRefresher>();
            services.AddSingleton<IControllerActivator, ModularControllerActivator>();
            services.AddSingleton<IPluginAssemblyLoader, PluginAssemblyLoader>();
            services.AddSingleton<IPluginFileService, PluginFileService>();
            services.AddSingleton<IShellHost, ShellHost>();
            services.AddSingleton<IShellSwitchLog>(sp => (ShellHost)sp.GetRequiredService<IShellHost>());
            services.AddSingleton<PluginManager>();
            services.AddSingleton<IPluginWatcher, PluginWatcher>();
            services.AddSingleton<IMenuModuleSource, MenuModuleSource>();

            // 4. Security: JWT Bearer 校验管道。用户/RBAC 实现由插件注册；缺省失败关闭。
            services.AddHttpContextAccessor();
            services.AddLogging();
            services.AddDataProtection();

            // 启动即解析签名密钥：缺失就拒绝启动，不静默退回弱密钥。多实例部署下各节点取值必须一致。
            var jwtSecret = JwtAuthDefaults.ResolveSecretKey(configuration);

            var jwtIssuer = configuration["Jwt:Issuer"] ?? JwtAuthDefaults.Issuer;
            var jwtAudience = configuration["Jwt:Audience"] ?? JwtAuthDefaults.Audience;
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
                        ValidateIssuer = !string.IsNullOrEmpty(jwtIssuer),
                        ValidIssuer = jwtIssuer,
                        ValidateAudience = !string.IsNullOrEmpty(jwtAudience),
                        ValidAudience = jwtAudience,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromSeconds(30),
                        NameClaimType = ClaimTypes.Name,
                        RoleClaimType = ClaimTypes.Role
                    };
                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            // 协商走 fetch，能带 Authorization。浏览器 WebSocket 带不上这个头，
                            // SignalR 只会把同一枚令牌放在 /_blazor 的 access_token 查询里。
                            // 这个回调早于处理器读取 Authorization。若先把 Cookie 写入 Token，
                            // 协商会认 Cookie、握手认查询，两者不一致时 Blazor 连接会被 403 拒绝。
                            if (string.IsNullOrEmpty(context.Token))
                            {
                                context.Token = ResolveRequestToken(context.Request);
                            }

                            return Task.CompletedTask;
                        },
                        // 签名、有效期之外再比对安全戳：改密、强制下线轮换安全戳后，旧访问令牌立即失效
                        OnTokenValidated = async context =>
                        {
                            var principal = context.Principal;
                            var userCode = principal?.FindFirst("UserCode")?.Value ?? principal?.FindFirst(ClaimTypes.Name)?.Value;
                            var stamp = principal?.FindFirst("SecurityStamp")?.Value;
                            var users = context.HttpContext.RequestServices.GetService<ACLPlugins.Abstractions.Security.IUserService>();
                            if (users == null || string.IsNullOrEmpty(userCode) || string.IsNullOrEmpty(stamp))
                            {
                                context.Fail("会话无法校验安全戳");
                                return;
                            }

                            bool valid;
                            // 每个已登录请求都会开，只记 Debug。
                            using (ACLPlugins.Security.DataAuthContext.LoadAll("认证阶段还没有当前用户：按系统代码读用户安全戳", audit: false))
                            {
                                valid = await users.ValidateSecurityStampAndExpiryAsync(userCode, stamp);
                            }
                            if (!valid) context.Fail("会话已失效（安全戳已轮换、账号停用或到期）");
                        }
                    };
                });
            services.AddAuthorization();

            services.AddCommandHandler<EntityCrudHandler>();
            services.AddSingleton(new JwtTokenService(jwtSecret, configuration));
            services.AddSingleton<IJwtTokenService>(sp => sp.GetRequiredService<JwtTokenService>());
            // Blazor 宿主会再覆盖一层，把页面会话的认证状态接进来（见 AddBlazorPrincipalAccessor）。
            services.TryAddScoped<ACLPlugins.Security.ICurrentPrincipalAccessor, CurrentPrincipalAccessor>();
            services.TryAddScoped<ACLPlugins.Security.ICurrentUserService, DenyAllCurrentUserService>();
            services.TryAddSingleton<IPermissionCatalog, EmptyPermissionCatalog>();
            // 时间：库里存 UTC。按站点时区换算的 ILocalClock 由 Foundation 注册（AddSiteTimeZone）。
            services.AddSingleton<ACLPlugins.Abstractions.Time.IClock, ACLPlugins.Core.Time.SystemClock>();

            // 本地化：默认线程语言固定 zh-CN；只切 UICulture，保持 CurrentCulture 为 zh-CN
            var defaultCulture = new CultureInfo(UiText.DefaultCulture);
            CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultCulture;

            services.TryAddSingleton<PoCatalogRegistry>(sp =>
            {
                var logger = sp.GetService<Microsoft.Extensions.Logging.ILogger<PoCatalogRegistry>>();
                var env = sp.GetService<IWebHostEnvironment>();
                var registry = new PoCatalogRegistry(logger);
                registry.DiscoverLoadedAssemblies(env?.ContentRootPath);
                UiText.Configure(registry);
                return registry;
            });

            services.Configure<RequestLocalizationOptions>(locOptions =>
            {
                locOptions.DefaultRequestCulture = new RequestCulture(UiText.DefaultCulture, UiText.DefaultCulture);
                locOptions.SupportedCultures = new[] { new CultureInfo(UiText.DefaultCulture) };
                locOptions.SupportedUICultures = new[]
                {
                    new CultureInfo("zh-CN"),
                    new CultureInfo("en-US")
                };
                locOptions.RequestCultureProviders = new IRequestCultureProvider[]
                {
                    new CookieRequestCultureProvider(),
                    new SiteDefaultCultureProvider(ctx =>
                        ctx.RequestServices.GetService<ACLPlugins.Content.Settings.ISiteSettingsService>()
                        ?? ctx.RequestServices.GetService<IShellHost>()?.ActiveShell?.ServiceProvider.GetService<ACLPlugins.Content.Settings.ISiteSettingsService>())
                };
            });

            services.AddSingleton<ACLPlugins.Abstractions.Routing.IClientErrorMapper, ACLPlugins.Runtime.Errors.DefaultClientErrorMapper>();
            services.AddSingleton<System.Diagnostics.DistributedContextPropagator>(new ACLPlugins.Abstractions.Routing.NoInboundTracePropagator());
            // 日志经 ILogger 的 Activity 作用域带同一 TraceId
            services.Configure<Microsoft.Extensions.Logging.LoggerFactoryOptions>(o =>
                o.ActivityTrackingOptions = Microsoft.Extensions.Logging.ActivityTrackingOptions.TraceId | Microsoft.Extensions.Logging.ActivityTrackingOptions.SpanId);

            // 4.1 ACL Plugin Routing & HTTP Endpoints
            services.AddAclPluginRouting();
            services.AddSingleton<IServiceInvoker>(sp =>
            {
                var inner = new ACLPlugins.Runtime.Routing.Services.DefaultServiceInvoker(
                    sp.GetRequiredService<ILogger<ACLPlugins.Runtime.Routing.Services.DefaultServiceInvoker>>());
                return new ShellAwareServiceInvoker(inner);
            });

            // 5. Database (SqlSugar) & Dynamic Data
            services.AddGlobalSqlSugarClient(configuration);
            services.AddScoped<IDynamicDataRepository, DynamicDataRepository>();

            // 6. Dynamic Event Publisher & Transport
            services.AddSingleton<DynamicEventPublisher>();

            var transportMode = configuration["EventBus:Transport"] ?? "InProcess";
            if (transportMode.Equals("RabbitMQ", StringComparison.OrdinalIgnoreCase))
            {
                services.AddSingleton<IConnection>(sp =>
                {
                    var factory = new ConnectionFactory
                    {
                        HostName = configuration["RabbitMQ:Host"] ?? "localhost",
                        Port = int.Parse(configuration["RabbitMQ:Port"] ?? "5672"),
                        UserName = configuration["RabbitMQ:User"] ?? "acl",
                        Password = configuration["RabbitMQ:Password"] ?? "admin123",
                        VirtualHost = configuration["RabbitMQ:VHost"] ?? "/"
                    };
                    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
                });
                services.AddSingleton<IEventBusTransport, RabbitMqEventBusTransport>();
                Log.Information("[EventBus] Transport mode: RabbitMQ");
            }
            else if (transportMode.Equals("Redis", StringComparison.OrdinalIgnoreCase))
            {
                services.TryAddSingleton<IEventBusTransport>(_ => throw new FatalStartupException(
                    "EventBus:Transport=Redis 需要宿主调用 AddAclRedis 注册 Redis 传输层。"));
                Log.Information("[EventBus] Transport mode: Redis (delegated to ACLPlugins.Redis)");
            }
            else if (transportMode.Equals("InProcess", StringComparison.OrdinalIgnoreCase))
            {
                services.AddSingleton<IEventBusTransport, NullEventBusTransport>();
                Log.Information("[EventBus] Transport mode: InProcess (single machine)");
            }
            else
            {
                throw new FatalStartupException(
                    $"EventBus:Transport 取值无效：{transportMode}，只支持 InProcess、RabbitMQ、Redis。");
            }

            services.AddSingleton<IEventPublisher, HybridEventPublisher>();
            services.AddHostedService<EventBusConsumerService>();
            services.AddDistributedMemoryCache();
            services.TryAddSingleton<ACLPlugins.Abstractions.Locking.IDistributedLock, ACLPlugins.Abstractions.Locking.LocalDistributedLock>();

            return services;
        }

        public static async Task<IApplicationBuilder> UseAclRuntimeAsync(this IApplicationBuilder app, string? errorPagePath = null)
        {
            var options = app.ApplicationServices.GetService<AclRuntimeOptions>() ?? new AclRuntimeOptions();
            var pluginsDir = app.ApplicationServices.GetRequiredService<IPluginFileService>().PluginsDir;

            if (!Directory.Exists(pluginsDir))
            {
                Directory.CreateDirectory(pluginsDir);
            }

            var shellHost = app.ApplicationServices.GetRequiredService<IShellHost>();
            if (shellHost is ShellHost sh)
            {
                await sh.InitializeAsync();
            }

            var poRegistry = app.ApplicationServices.GetRequiredService<PoCatalogRegistry>();
            var hostEnv = app.ApplicationServices.GetService<IWebHostEnvironment>();
            poRegistry.DiscoverLoadedAssemblies(hostEnv?.ContentRootPath);
            UiText.Configure(poRegistry);

            if (options.EnableWatcher)
            {
                var pluginWatcher = app.ApplicationServices.GetRequiredService<IPluginWatcher>();
                pluginWatcher.StartWatching(pluginsDir);
            }

            app.UseMiddleware<ACLPlugins.Runtime.Errors.AclTraceMiddleware>();
            app.UseRequestLocalization();
            app.Use(async (ctx, next) =>
            {
                if (Microsoft.AspNetCore.Http.HttpMethods.IsGet(ctx.Request.Method) &&
                    string.Equals(ctx.Request.Path.Value, "/culture/set", StringComparison.OrdinalIgnoreCase))
                {
                    var requested = ctx.Request.Query["culture"].ToString();
                    var matched = UiText.SupportedCultures.FirstOrDefault(c =>
                        string.Equals(c, requested, StringComparison.OrdinalIgnoreCase)) ?? UiText.DefaultCulture;

                    var cookieValue = CookieRequestCultureProvider.MakeCookieValue(
                        new RequestCulture(UiText.DefaultCulture, matched));
                    ctx.Response.Cookies.Append(
                        CookieRequestCultureProvider.DefaultCookieName,
                        cookieValue,
                        new Microsoft.AspNetCore.Http.CookieOptions
                        {
                            Expires = DateTimeOffset.UtcNow.AddYears(1),
                            Path = "/",
                            SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax,
                            IsEssential = true
                        });

                    var redirectUri = ctx.Request.Query["redirectUri"].ToString();
                    var safeRedirect = !string.IsNullOrWhiteSpace(redirectUri)
                                       && redirectUri.StartsWith('/')
                                       && !redirectUri.StartsWith("//", StringComparison.Ordinal)
                                       && !redirectUri.StartsWith("/\\", StringComparison.Ordinal)
                        ? redirectUri
                        : "/";
                    ctx.Response.Redirect(safeRedirect, permanent: false);
                    return;
                }

                await next();
            });
            if (!string.IsNullOrEmpty(errorPagePath))
                app.UseExceptionHandler(errorPagePath, createScopeForErrors: true);
            app.UseMiddleware<ACLPlugins.Runtime.Errors.AclPipelineExceptionMiddleware>();
            app.UseAuthentication();
            app.UseAuthorization();
            // SignalR 在自己的端点管道里才开 WebSocket；ShellMiddleware 要先认出长连接，才不会让它占着租约
            app.UseWebSockets();
            app.UseMiddleware<ShellMiddleware>();
            app.UseAclPluginRouting();

            return app;
        }

        /// <summary>
        /// 显式令牌优先于 Cookie。查询参数只接受 Blazor 连接路径，避免其它接口从 URL 取令牌。
        /// 返回 null 表示这张请求没有可用来源。
        /// </summary>
        private static string? ResolveRequestToken(Microsoft.AspNetCore.Http.HttpRequest request)
        {
            if (request.Path.StartsWithSegments("/_blazor")
                && request.Query.TryGetValue("access_token", out var accessToken))
            {
                var queryToken = accessToken.ToString().Trim();
                if (queryToken.Length > 0)
                {
                    return queryToken;
                }
            }

            var authorization = request.Headers.Authorization.ToString();
            const string bearerPrefix = "Bearer ";
            if (authorization.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var headerToken = authorization[bearerPrefix.Length..].Trim();
                if (headerToken.Length > 0)
                {
                    return headerToken;
                }
            }

            if (request.Cookies.TryGetValue(JwtAuthDefaults.AccessTokenCookieName, out var cookieToken)
                && !string.IsNullOrWhiteSpace(cookieToken))
            {
                return cookieToken;
            }

            return null;
        }
    }
}

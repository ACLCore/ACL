using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Runtime.Services.Shell;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Runtime.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.TestSupport
{
    /// <summary>
    /// 测试宿主统一组装入口：复用真实 <see cref="AclRuntimeExtensions.AddAclRuntime"/> 并注入测试必需配置，需在测试自定义服务注册前调用以便覆盖。
    /// 调用后自动恢复进程级静态 DbFactory.Db 原值，避免影响并行测试。
    /// </summary>
    public static class AclRuntimeTestWiring
    {
        internal static readonly object GlobalDbGate = new();

        public static IServiceCollection AddAclRuntimeForTests(this IServiceCollection services, ISqlSugarClient? db = null, string? pluginsDirectory = null, string eventBusTransport = "InProcess")
        {
            string connectionString;
            SqlSugar.DbType dbType;
            if (db != null)
            {
                connectionString = db.CurrentConnectionConfig.ConnectionString;
                dbType = db.CurrentConnectionConfig.DbType;
            }
            else
            {
                connectionString = $"Data Source={Path.Combine(Path.GetTempPath(), $"AclRuntimeWiring_{Guid.NewGuid():N}.sqlite")}";
                dbType = SqlSugar.DbType.Sqlite;
            }

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SecretKey"] = "acl-tests-only-secret-key-0123456789abcdef",
                    ["ConnectionConfigs:0:ConfigId"] = "DefaultConnection",
                    ["ConnectionConfigs:0:ConnectionString"] = connectionString,
                    ["ConnectionConfigs:0:DbType"] = dbType.ToString(),
                    ["IdGenerator:WorkerId"] = "0",
                    ["EventBus:Transport"] = eventBusTransport,
                    // 启动 Shell（UseAclRuntimeForTestsAsync）时扫的插件目录：缺省每个容器一个空临时目录；要装测试插件时传 TestPluginFolder 建好的目录。不监听文件
                    ["AclRuntime:PluginsPath"] = pluginsDirectory ?? Path.Combine(Path.GetTempPath(), $"AclRuntimePlugins_{Guid.NewGuid():N}"),
                    ["AclRuntime:EnableWatcher"] = "false"
                })
                .Build();

            EntityRuntime.IdGenerator ??= new SnowflakeIdGenerator(workerId: 0);
            // AddAclRuntime 把本宿主的库写进进程级 DbFactory.Db（产品 ServiceCollectionExtensions.RegisterSqlSugar），
            // 它的 setter 同时改 EntityRuntime.LazyLoader 这个全局兜底。两个宿主并行启动时，各自“取旧值→改→还原”会丢更新：
            // A 取到 null，B 取到 A 的库，A 还原成 null，B 再还原成 A 的库 —— 全局懒加载就永远指向一个已释放、没有业务表的宿主库，
            // 依赖“全局为空则不懒加载”的测试（QMS 等）随即报 no such table。所以：全进程串行这一小段，并且只在全局仍是本宿主写的值时才还原。
            lock (GlobalDbGate)
            {
                var previousDb = DbFactory.Db;
                try
                {
                    services.AddAclRuntime(configuration);
                }
                finally
                {
                    // 只撤回本宿主写进去的那个值；期间别的测试自己写的值不动
                    if (DbFactory.Db is { } hostDb && !ReferenceEquals(hostDb, previousDb))
                        DbFactory.Db = previousDb;
                }
            }
            return services;
        }

        /// <summary>
        /// 启动：走宿主同一条路径 <see cref="AclRuntimeExtensions.UseAclRuntimeAsync"/>（建插件目录、ShellHost.InitializeAsync 起第一代 Shell、
        /// 认证/授权、ShellMiddleware、插件路由中间件），不另写启动逻辑。宿主的 Configure 里调用；测试自己的身份中间件放在它前面。
        /// 测试专用端点要登记到当前 Shell 的路由表（请求绑定当前插件版本后用的是它），传 <paramref name="registerRoutes"/>。
        /// </summary>
        public static async Task UseAclRuntimeForTestsAsync(this IApplicationBuilder app, Action<IServiceRouter>? registerRoutes = null)
        {
            await app.UseAclRuntimeAsync();
            if (registerRoutes != null)
            {
                var shell = app.ApplicationServices.GetRequiredService<IShellHost>().ActiveShell
                    ?? throw new InvalidOperationException("UseAclRuntimeAsync 之后 Shell 仍未就绪");
                registerRoutes(shell.ServiceProvider.GetRequiredService<IServiceRouter>());
            }
        }

        /// <summary>
        /// 不需要 HTTP 的测试（直接从 DI 取 ICommandDispatcher 等）：起一个最小 TestServer 宿主，
        /// 组装 = <see cref="AddAclRuntimeForTests"/> + <paramref name="configureServices"/>，启动 = <see cref="UseAclRuntimeForTestsAsync"/>。
        /// 用完 Dispose 宿主。
        /// </summary>
        public static async Task<IHost> StartAclRuntimeHostForTestsAsync(
            Action<IServiceCollection> configureServices,
            ISqlSugarClient? db = null,
            Action<IApplicationBuilder>? beforeRuntime = null,
            Action<IServiceRouter>? registerRoutes = null)
        {
            return await new HostBuilder()
                .ConfigureWebHost(web =>
                {
                    web.UseTestServer();
                    web.ConfigureServices(services =>
                    {
                        services.AddAclRuntimeForTests(db);
                        configureServices(services);
                    });
                    web.Configure(app =>
                    {
                        beforeRuntime?.Invoke(app);
                        app.UseAclRuntimeForTestsAsync(registerRoutes).GetAwaiter().GetResult();
                    });
                })
                .StartAsync();
        }
    }

    /// <summary>
    /// 测试插件目录（dr eggbot 2026-10-12 裁定：测试专用服务装成真插件，不在宿主里开口子）。
    /// 建一个临时插件根目录，把测试插件 dll 按生产布局放进 <c>&lt;根&gt;/Tests.ScopeHttpPlugin/ACLPlugins.Tests.ScopeHttpPlugin.dll</c>，
    /// 并写 config.json 选择服务组（profile）。ShellHost 走真实加载路径装它。宿主容器释放时删除目录。
    /// </summary>
    public sealed class TestPluginFolder : IDisposable
    {
        public const string ScopeHttpPluginAssembly = "ACLPlugins.Tests.ScopeHttpPlugin";
        public string PluginsDirectory { get; }

        private TestPluginFolder(string root) => PluginsDirectory = root;

        public static TestPluginFolder CreateScopeHttp(string profile)
        {
            var root = Path.Combine(Path.GetTempPath(), $"AclTestPlugins_{Guid.NewGuid():N}");
            var dir = Path.Combine(root, "Tests.ScopeHttpPlugin");
            Directory.CreateDirectory(dir);
            var source = Path.Combine(AppContext.BaseDirectory, ScopeHttpPluginAssembly + ".dll");
            if (!File.Exists(source))
                throw new FileNotFoundException("测试插件没有随测试输出（检查 ProjectReference Tests/TestPlugins/ScopeHttpPlugin）", source);
            File.Copy(source, Path.Combine(dir, ScopeHttpPluginAssembly + ".dll"));
            var pdb = Path.ChangeExtension(source, ".pdb");
            if (File.Exists(pdb)) File.Copy(pdb, Path.Combine(dir, ScopeHttpPluginAssembly + ".pdb"));
            File.WriteAllText(Path.Combine(dir, "config.json"), "{ \"profile\": \"" + profile + "\" }");
            return new TestPluginFolder(root);
        }

        public void Dispose()
        {
            try { if (Directory.Exists(PluginsDirectory)) Directory.Delete(PluginsDirectory, recursive: true); } catch { }
        }
    }
}

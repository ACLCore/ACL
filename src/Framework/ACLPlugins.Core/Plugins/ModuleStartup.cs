using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ACLPlugins.Abstractions;
using ACLPlugins.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 统一的模块启动基类（每个业务/核心模块的唯一启动入口基类）。
    /// 集成了依赖注入服务注册、运行时管道初始化、声明式 Manifest 元数据以及本地配置读取。
    /// </summary>
    public abstract class ModuleStartup : IModuleStartup
    {
        private ManifestAttribute? _manifestCache;

        /// <summary>
        /// 模块声明式元数据清单 (名片)
        /// </summary>
        public ManifestAttribute Manifest => _manifestCache ??= ManifestAttribute.Extract(GetType().Assembly, GetType());

        /// <summary>
        /// 模块启动优先级（默认从 Manifest.Order 读取）
        /// </summary>
        public virtual int Order => Manifest.Order;

        /// <summary>
        /// 插件部署目录。Host 从 plugins/{Name}/ 加载时注入；
        /// LoadFromStream 时 Assembly.Location 为空，必须靠这个路径读 config.json。
        /// </summary>
        public string? PluginDirectory { get; set; }

        /// <summary>
        /// 注册 DI 服务（在容器构建前调用）
        /// </summary>
        public virtual void ConfigureServices(IServiceCollection services) { }
        
        /// <summary>
        /// 运行时初始化（在容器构建后调用，按 Order 顺序精准调度）
        /// </summary>
        public virtual void Configure(IServiceProvider serviceProvider) 
        {
            Initialize(serviceProvider);
        }

        /// <summary>
        /// 兜底初始化逻辑
        /// </summary>
        public virtual void Initialize(IServiceProvider serviceProvider) { }

        /// <summary>
        /// 是否在启动时建表。读取本插件目录 config.json 的 startup.initTables，缺省 false。
        /// </summary>
        protected bool ShouldInitTables() => PluginStartupOptions.Load(GetPluginDirectory()).InitTables;

        /// <summary>
        /// 是否在启动时同步 SysModule 目录。读取 startup.syncCatalog，缺省 false。
        /// </summary>
        protected bool ShouldSyncCatalog() => PluginStartupOptions.Load(GetPluginDirectory()).SyncCatalog;

        /// <summary>
        /// 是否在启动时把本插件默认侧栏菜单合并进 SYS_MENU。
        /// 读取 config.json 的 menu.autoRegisterMenus（也兼容 startup / 根级），缺省 true。
        /// </summary>
        protected bool ShouldAutoRegisterMenus() => PluginStartupOptions.Load(GetPluginDirectory()).AutoRegisterMenus;

        /// <summary>注册 <see cref="IMenuRegistrar"/>，并注入插件级 AutoRegisterMenus 开关。</summary>
        protected void AddMenuRegistrar<TRegistrar>(IServiceCollection services)
            where TRegistrar : class, IMenuRegistrar, new()
        {
            var enabled = ShouldAutoRegisterMenus();
            services.AddSingleton<IMenuRegistrar>(new PluginMenuRegistrarGate(new TRegistrar(), enabled));
        }

        /// <summary>
        /// 仅当 config.json 中 startup.initTables=true 时建表。
        /// </summary>
        protected void InitTablesIfEnabled(IServiceProvider serviceProvider, params Type[] entityTypes)
        {
            if (serviceProvider == null || entityTypes == null || entityTypes.Length == 0) return;
            if (!ShouldInitTables()) return;

            using var scope = serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<ACLPlugins.Data.IDbContext>();
            dbContext.InitTables(entityTypes);
        }

        protected virtual string GetPluginDirectory()
        {
            if (!string.IsNullOrWhiteSpace(PluginDirectory))
                return PluginDirectory;

            var location = GetType().Assembly.Location;
            if (!string.IsNullOrWhiteSpace(location))
                return Path.GetDirectoryName(location) ?? AppContext.BaseDirectory;

            return AppContext.BaseDirectory;
        }

        /// <summary>
        /// 读取模块本地配置文件 (例如 config.json)
        /// </summary>
        protected virtual IConfiguration GetConfiguration(string configFileName = "config.json")
        {
            var pluginDirectory = GetPluginDirectory();
            return new ConfigurationBuilder()
                .SetBasePath(pluginDirectory)
                .AddJsonFile(configFileName, optional: true)
                .Build();
        }

        /// <summary>
        /// 获取模块数据库连接字符串
        /// </summary>
        protected virtual string? GetConnectionString(IServiceProvider provider, string name = "DefaultConnection")
        {
            var pluginConfig = GetConfiguration();
            string? connectionString = pluginConfig.GetConnectionString(name);

            if (string.IsNullOrEmpty(connectionString))
            {
                var hostConfig = provider.GetService<IConfiguration>();
                connectionString = hostConfig?.GetConnectionString(name);
            }

            return connectionString;
        }

        public virtual string? GetExternalUIFilePath() => null;
    }

    /// <summary>
    /// 按插件 config 门控的菜单登记包装器。
    /// </summary>
    internal sealed class PluginMenuRegistrarGate : IMenuRegistrar
    {
        private readonly IMenuRegistrar _inner;

        public PluginMenuRegistrarGate(IMenuRegistrar inner, bool autoRegisterMenus)
        {
            _inner = inner;
            AutoRegisterMenus = autoRegisterMenus;
        }

        public bool AutoRegisterMenus { get; }

        public IEnumerable<MenuRegistration> GetMenus()
        {
            if (!AutoRegisterMenus) return Array.Empty<MenuRegistration>();
            return QualifyAll();
        }

        public IEnumerable<string> GetServedPaths() =>
            QualifyAll().Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p));

        private IEnumerable<MenuRegistration> QualifyAll()
        {
            var module = PermissionCodes.ModuleFromAssembly(_inner.GetType().Assembly);
            return _inner.GetMenus().Select(item => CopyWithPath(item, ViewMenuPaths.Qualify(module, item.Path)));
        }

        private static MenuRegistration CopyWithPath(MenuRegistration item, string path) => new()
        {
            Code = item.Code,
            Title = item.Title,
            ParentCode = item.ParentCode,
            Path = path,
            IconClass = item.IconClass,
            PermissionCode = item.PermissionCode,
            SortOrder = item.SortOrder,
            IsSystem = item.IsSystem,
            Expanded = item.Expanded,
            AutoRegisterMenus = item.AutoRegisterMenus
        };
    }

    /// <summary>
    /// PluginStartup 命名别名，与 ModuleStartup 完全等价。
    /// </summary>
    public abstract class PluginStartup : ModuleStartup { }
}

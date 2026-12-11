using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.Commands;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ACLPlugins.Abstractions;
using ACLPlugins.Runtime.Services;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;


namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>加载插件并构建独立的一代 Shell，不切换活动代和全局路由。</summary>
    internal sealed class ShellBuilder
    {
        private readonly IServiceProvider _rootProvider;
        private readonly IPluginAssemblyLoader _assemblyLoader;
        private readonly IConfiguration _configuration;
        private readonly string _pluginsDirectory;
        private readonly PluginServicesConfigurators? _pluginServices;
        private readonly ILogger _logger;

        public ShellBuilder(IServiceProvider rootProvider, IPluginAssemblyLoader assemblyLoader,
            IConfiguration configuration, string pluginsDirectory, ILogger logger)
        {
            _rootProvider = rootProvider;
            _assemblyLoader = assemblyLoader;
            _configuration = configuration;
            _pluginsDirectory = pluginsDirectory;
            _pluginServices = rootProvider.GetService<PluginServicesConfigurators>();
            _logger = logger;
        }

        /// <summary>
        /// 插件目录此刻这一组入口 DLL 的指纹：目录名 + 文件 Hash，停用的记为 off。
        /// 构建前算、提交后存；和下一次比较相同，说明磁盘上没有任何插件变化。
        /// </summary>
        public string ComputePluginFingerprint()
        {
            if (!Directory.Exists(_pluginsDirectory)) return string.Empty;

            var disabled = PluginStateFile.LoadDisabled(_pluginsDirectory);
            var sb = new System.Text.StringBuilder();
            foreach (var dir in Directory.GetDirectories(_pluginsDirectory).OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(dir);
                if (PluginPaths.IsInternalDirectory(name)) continue;
                var dll = FindPluginDll(dir, name);
                if (!File.Exists(dll)) continue;
                sb.Append(name).Append('|').Append(disabled.Contains(name) ? "off" : ComputeFileHash(dll)).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>
        /// 隔离构建一代 Shell：加载插件 ALC、建容器、扫路由进本代路由表、跑模块启动。
        /// 不改路由全局表、不改 ApplicationParts、不改静态缓存；失败时上一代不受影响。
        /// </summary>
        public async Task<ShellContext> BuildAsync(int generation, bool isFirstShell)
        {
            var services = new ServiceCollection();
            var shellRouter = new ACLPlugins.Runtime.Routing.Services.DefaultServiceRouter(
                _rootProvider.GetRequiredService<ILoggerFactory>().CreateLogger<ACLPlugins.Runtime.Routing.Services.DefaultServiceRouter>());
            ShellServiceRegistration.Configure(services, _rootProvider, _configuration, shellRouter);

            var loadedPlugins = new List<PluginInfo>();
            var loadFailures = new List<PluginInfo>();
            var loadContexts = new List<CollectibleAssemblyLoadContext>();

            ServiceProvider? serviceProvider = null;
            var completed = false;
            try
            {
                if (Directory.Exists(_pluginsDirectory))
                {
                    var disabledPlugins = PluginStateFile.LoadDisabled(_pluginsDirectory);

                    // 按 Manifest.Order / 目录名排序：依赖方在拓扑排序阶段再校准
                    var pluginDirs = Directory.GetDirectories(_pluginsDirectory)
                        .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    foreach (var dir in pluginDirs)
                    {
                        string pluginName = Path.GetFileName(dir);
                        if (PluginPaths.IsInternalDirectory(pluginName)) continue;

                        if (disabledPlugins.Contains(pluginName))
                        {
                            // 停用的插件连程序集都不加载：没有服务、没有路由、没有后台任务、没有菜单。
                            // 只留一条记录给管理页看名字和版本、以及点「启用」。
                            var disabled = DescribeDisabledPlugin(dir, pluginName, generation);
                            if (disabled != null)
                            {
                                loadedPlugins.Add(disabled);
                                _logger.LogInformation("Plugin {PluginName} 已停用，跳过加载", pluginName);
                            }
                            continue;
                        }

                        var dllPath = FindPluginDll(dir, pluginName);

                        if (File.Exists(dllPath))
                        {
                            try
                            {
                                var results = _assemblyLoader.LoadFromPath(dllPath);
                                loadContexts.AddRange(results.Select(result => result.LoadContext).Distinct());
                                var result = results.FirstOrDefault();
                                if (result != null && result.Instance != null && result.Assembly != null)
                                {
                                    var startupOptions = PluginStartupOptions.Load(dir);
                                    if (result.Instance is ACLPlugins.Core.ModuleStartup moduleWithDir)
                                        moduleWithDir.PluginDirectory = dir;

                                    _logger.LogInformation(
                                        "Plugin {PluginName} startup flags: initTables={InitTables}, syncCatalog={SyncCatalog}",
                                        pluginName, startupOptions.InitTables, startupOptions.SyncCatalog);

                                    var manifest = ManifestAttribute.Extract(result.Assembly, result.Instance?.GetType());
                                    var pluginId = !string.IsNullOrWhiteSpace(manifest.Id) ? manifest.Id : pluginName;
                                    var fileVersion = System.Diagnostics.FileVersionInfo.GetVersionInfo(dllPath);

                                    loadedPlugins.Add(new PluginInfo
                                    {
                                        Id = pluginId,
                                        Manifest = manifest,
                                        Startup = result.Instance,
                                        LoadContext = result.LoadContext,
                                        LoadedAt = File.GetLastWriteTime(dllPath),
                                        AssemblyPath = dllPath,
                                        FileVersion = fileVersion.FileVersion ?? string.Empty,
                                        ProductVersion = fileVersion.ProductVersion ?? string.Empty,
                                        FileHash = ComputeFileHash(dllPath),
                                        ModuleVersionId = result.Assembly.ManifestModule.ModuleVersionId.ToString("N"),
                                        Generation = generation,
                                        PluginAssembly = result.Assembly,
                                        IsEnabled = true,
                                        State = PluginState.Active,
                                        StartupOptions = startupOptions
                                    });

                                }
                            }
                            catch (Exception ex)
                            {
                                var hint = DescribePluginFailure(ex);
                                _logger.LogError(ex, "加载插件失败 {Path}。{Hint}", dllPath, hint);
                                // 排在依赖检查之后再挂上，避免失败记录被当成「已经加载」。
                                loadFailures.Add(new PluginInfo
                                {
                                    Id = pluginName,
                                    Manifest = new ManifestAttribute { Id = pluginName, Name = pluginName },
                                    AssemblyPath = dllPath,
                                    Generation = generation,
                                    IsEnabled = true,
                                    State = PluginState.Failed,
                                    ErrorMessage = hint
                                });
                            }
                        }
                    }
                }

                loadedPlugins = PluginDependencyResolver.ResolveAndSort(loadedPlugins);
                loadedPlugins.AddRange(loadFailures);

                foreach (var plugin in loadedPlugins.Where(p => p.State == PluginState.Active))
                {
                    if (plugin.Startup is ACLPlugins.Abstractions.IModuleStartup moduleStartup)
                    {
                        moduleStartup.ConfigureServices(services);
                        services.AddSingleton<ACLPlugins.Abstractions.IModuleStartup>(moduleStartup);
                    }

                    // 命令随本代活动插件自动登记，页面声明只负责按钮展示。
                    if (plugin.PluginAssembly != null)
                    {
                        services.AddCommandHandlers(plugin.PluginAssembly);
                        ACLPlugins.UI.Definition.DataSources.DataSourceServices.AddDataSources(services, plugin.PluginAssembly);
                        services.AddSingleton(new ModulePageAssembly(plugin.PluginAssembly));
                    }

                    // 该插件自己的登记之后，按登记顺序调用宿主回调
                    _pluginServices?.Apply(plugin.Id, services);

                    if (plugin.PluginAssembly == null) continue;

                    var configTypes = plugin.PluginAssembly.GetTypes()
                        .Where(t => !t.IsAbstract && t.BaseType != null && t.BaseType.IsGenericType && t.BaseType.GetGenericTypeDefinition().Name == "EntityGridLayout`1");
                    foreach (var configType in configTypes)
                    {
                        services.AddSingleton(configType);
                    }

                    ACLPlugins.Data.MetadataBootstrapper.InitializeAssembly(plugin.PluginAssembly);
                }

                // Build the Shell's ServiceProvider
                serviceProvider = services.BuildServiceProvider();

                // Populate GridLayoutRegistry
                var viewConfigRegistry = serviceProvider.GetRequiredService<ACLPlugins.UI.Definition.IGridLayoutRegistry>();

                // 本代路由表：运行时基础端点 (DataEndpoint, TableConfigEndpoint) + 各插件端点。
                // 只写本代的表，不碰正在服务的那一代。
                foreach (var route in ACLPlugins.Runtime.Routing.Extensions.PluginRouteScanner.ScanAssembly(typeof(ShellHost).Assembly, "ACLPlugins.Runtime"))
                {
                    shellRouter.RegisterService(route);
                }

                foreach (var plugin in loadedPlugins)
                {
                    plugin.ServiceProvider = serviceProvider;
                    if (plugin.State == PluginState.Active && plugin.PluginAssembly != null)
                    {
                        viewConfigRegistry.ScanAssembly(plugin.PluginAssembly);

                        foreach (var route in ACLPlugins.Runtime.Routing.Extensions.PluginRouteScanner.ScanAssembly(plugin.PluginAssembly, plugin.Id))
                        {
                            shellRouter.RegisterService(route);
                        }
                    }
                }

                // 在启用本代 Shell 之前验证所有选择器身份与命令包含关系。
                serviceProvider.GetRequiredService<ACLPlugins.UI.Definition.DataSources.DataSourceRegistry>().ValidateBindings(serviceProvider.GetRequiredService<ModulePageDefinitions>().GetAll());
                serviceProvider.GetRequiredService<ACLPlugins.Security.IPermissionImplications>().Expand(Array.Empty<string>());

                var moduleStartups = serviceProvider.GetServices<ACLPlugins.Abstractions.IModuleStartup>()
                    .OrderBy(s => s.Order)
                    .ToList();

                await ShellModuleConfigurator.ConfigureAsync(
                    serviceProvider,
                    moduleStartups,
                    startup => loadedPlugins.FirstOrDefault(p => p.PluginAssembly == startup.GetType().Assembly),
                    isFirstShell: isFirstShell,
                    _logger);

                using (var runtimeSyncScope = serviceProvider.CreateScope())
                {
                    var runtimeCatalogSync = runtimeSyncScope.ServiceProvider.GetService<ACLPlugins.Abstractions.IModuleCatalogSync>();
                    if (runtimeCatalogSync != null)
                    {
                        await runtimeCatalogSync.SyncAssemblyAsync(typeof(ShellHost).Assembly);
                        _logger.LogInformation("Synced module catalog for ACLPlugins.Runtime");
                    }
                }

                var shell = new ShellContext(
                    serviceProvider,
                    _rootProvider.GetService<ApplicationPartManager>() ?? new ApplicationPartManager(),
                    loadedPlugins,
                    shellRouter,
                    generation,
                    _logger);
                completed = true;
                return shell;
            }
            finally
            {
                if (!completed)
                {
                    try
                    {
                        if (serviceProvider != null)
                            await serviceProvider.DisposeAsync();
                    }
                    finally
                    {
                        foreach (var context in loadContexts.Distinct())
                        {
                            if (context?.IsCollectible == true)
                                context.Unload();
                        }
                    }
                }
            }
        }

        private static string FindPluginDll(string dir, string pluginName)
        {
            string dllPath = Path.Combine(dir, $"ACLPlugins.{pluginName}.dll");
            if (!File.Exists(dllPath)) dllPath = Path.Combine(dir, $"{pluginName}.dll");

            if (!File.Exists(dllPath))
            {
                var depsFiles = Directory.GetFiles(dir, "*.deps.json");
                if (depsFiles.Any())
                {
                    var candidate = depsFiles.First().Replace(".deps.json", ".dll");
                    if (File.Exists(candidate)) dllPath = candidate;
                }
            }
            if (!File.Exists(dllPath))
            {
                dllPath = Directory.GetFiles(dir, "*.dll").FirstOrDefault(f => !Path.GetFileName(f).StartsWith("System.") && !Path.GetFileName(f).StartsWith("Microsoft.")) ?? "";
            }

            return dllPath;
        }

        /// <summary>
        /// 停用插件只看磁盘，不加载程序集。显示名读清单里的 Name，读不到再用目录名。
        /// 版本取 DLL 文件版本。没有 DLL 的目录返回 null（空目录不算插件）。
        /// </summary>
        private static PluginInfo? DescribeDisabledPlugin(string dir, string pluginName, int generation)
        {
            var dllPath = FindPluginDll(dir, pluginName);
            if (!File.Exists(dllPath)) return null;

            var fileVersion = System.Diagnostics.FileVersionInfo.GetVersionInfo(dllPath);
            var assemblyName = Path.GetFileNameWithoutExtension(dllPath);
            var displayName = PluginManifestNameReader.TryRead(dllPath);
            return new PluginInfo
            {
                Id = pluginName,
                Manifest = new ManifestAttribute
                {
                    Id = pluginName,
                    Name = string.IsNullOrWhiteSpace(displayName) ? pluginName : displayName,
                    Version = fileVersion.FileVersion ?? "-",
                    Description = fileVersion.FileDescription ?? assemblyName
                },
                LoadedAt = File.GetLastWriteTime(dllPath),
                AssemblyPath = dllPath,
                FileVersion = fileVersion.FileVersion ?? string.Empty,
                ProductVersion = fileVersion.ProductVersion ?? string.Empty,
                FileHash = ComputeFileHash(dllPath),
                Generation = generation,
                IsEnabled = false,
                State = PluginState.Disabled,
                StartupOptions = PluginStartupOptions.Load(dir)
            };
        }

        private static string ComputeFileHash(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        }

        internal static string DescribePluginFailure(Exception ex)
        {
            if (ex is ReflectionTypeLoadException reflection)
            {
                var inner = reflection.LoaderExceptions?.FirstOrDefault(e => e != null);
                if (inner != null)
                    return DescribePluginFailure(inner);
            }

            var root = ex;
            while (root.InnerException != null)
                root = root.InnerException;

            if (root is MissingMethodException)
                return "插件 DLL 与当前 Host 的 ACLPlugins.Core 不一致，请重新编译该插件并覆盖 plugins 目录。";

            if (root is FileNotFoundException missing && !string.IsNullOrWhiteSpace(missing.FileName))
                return $"缺少依赖程序集 {missing.FileName.Split(',')[0]}，请放到插件目录或先启用对应插件。";

            return root.Message;
        }
    }
}

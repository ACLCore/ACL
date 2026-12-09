using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Reflection;
using ACLPlugins.Core;
using ACLPlugins.Core.Security;
using ACLPlugins.Core.Framework;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.Security.Services
{
    /// <summary>
    /// 扫描到的模块定义 DTO。
    /// </summary>
    public class ScannedModuleDto
    {
        public string ModuleCode { get; set; } = string.Empty;
        public string PluginId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Tags { get; set; }
        public string? Description { get; set; }
        public int SortOrder { get; set; }
        public List<ScannedPageViewDto> PageViews { get; set; } = new List<ScannedPageViewDto>();

        /// <summary>
        /// 本模块在服务路由表里的路由（API 端点与 AI 工具）。原样引用 <see cref="ApiFunctionInfo"/>，权限码不重算。
        /// null 表示没有路由表（如单元测试），同步时跳过 API/AI，不把已有行置为无效。
        /// </summary>
        public List<ApiFunctionInfo>? Routes { get; set; }
    }

    /// <summary>
    /// 扫描到的页面视图定义。
    /// </summary>
    public class ScannedPageViewDto
    {
        public string ViewCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int SortOrder { get; set; }
        public string? Description { get; set; }
        /// <summary>Page 或 Api。</summary>
        public string ResourceKind { get; set; } = "Page";
        public List<ScannedButtonDto> Buttons { get; set; } = new List<ScannedButtonDto>();
    }

    /// <summary>
    /// 扫描到的操作按钮定义。
    /// </summary>
    public class ScannedButtonDto
    {
        public string ButtonCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Icon { get; set; }
        public int SortOrder { get; set; }
        public string? Description { get; set; }
    }

    /// <summary>
    /// 权限目录扫描器：反射扫描已加载插件（含无 Manifest 的 Runtime）的 PageView 命令与自定义页面按钮。
    /// API 端点与 AI 工具元数据直接从 <see cref="IServiceRouter.GetAllRoutes"/> 按模块归属收集至 <see cref="ScannedModuleDto.Routes"/>。
    /// </summary>
    public class ModuleScanService
    {
        private readonly IServiceRouter? _router;

        private readonly ModulePageDefinitions? _pages;

        public ModuleScanService(IServiceRouter? router = null, ModulePageDefinitions? pages = null)
        {
            _router = router;
            _pages = pages;
        }

        /// <summary>
        /// 路由是否属于某模块：服务类型所在程序集名等于 ModuleCode，或 PluginId 规范化后与模块一致
        /// （与 PluginManager.GetPluginEndpoints 的判定相同）。
        /// </summary>
        public static bool RouteBelongsTo(ApiFunctionInfo route, string moduleCode, string? pluginId)
        {
            if (route == null || string.IsNullOrWhiteSpace(moduleCode)) return false;
            var asmName = route.ServiceType?.Assembly.GetName().Name;
            if (!string.IsNullOrEmpty(asmName) && string.Equals(asmName, moduleCode, StringComparison.Ordinal)) return true;
            if (string.IsNullOrWhiteSpace(route.PluginId)) return false;
            var routeModule = PermissionCodes.NormalizeModule(route.PluginId);
            return string.Equals(routeModule, PermissionCodes.NormalizeModule(moduleCode), StringComparison.Ordinal)
                || (!string.IsNullOrWhiteSpace(pluginId)
                    && string.Equals(routeModule, PermissionCodes.NormalizeModule(pluginId), StringComparison.Ordinal));
        }

        private List<ApiFunctionInfo>? RoutesFor(Assembly assembly, string moduleCode, string pluginId)
        {
            if (_router == null) return null;
            var all = _router.GetAllRoutes();
            // Shell 重新加载插件期间路由器是空的：返回 null 表示「这次不同步接口和 AI 工具」，
            // 避免把表里已有的行当成代码里去掉了。
            if (all == null || !all.Any()) return null;
            var own = all
                .Where(r => RouteBelongsTo(r, moduleCode, pluginId))
                .OrderBy(r => r.ServiceName, StringComparer.Ordinal)
                .ThenBy(r => r.FullPath, StringComparer.Ordinal)
                .ThenBy(r => r.HttpMethod, StringComparer.Ordinal)
                .ToList();
            // 单个插件热重载时，程序集里还有接口类，但路由器里暂时没有它的路由：同样跳过，不删它的接口行。
            if (own.Count == 0 && DeclaresApiRoutes(assembly)) return null;
            return own;
        }

        private static bool DeclaresApiRoutes(Assembly assembly)
        {
            Type[] types;
            types = GetCatalogTypes(assembly);
            return types.Any(t => t.IsClass && !t.IsAbstract && t.GetCustomAttribute<ApiRouteAttribute>(false) != null);
        }

        public List<ScannedModuleDto> ScanAll()
        {
            var assemblies = PluginAssemblyCatalog.EnumerateAssemblies()
                .Where(IsPluginAssembly)
                .ToList();

            var modules = new List<ScannedModuleDto>();
            foreach (var assembly in assemblies)
            {
                var scanned = ScanAssembly(assembly);
                if (scanned != null) modules.Add(scanned);
            }

            return modules
                .OrderBy(m => m.SortOrder)
                .ThenBy(m => m.ModuleCode, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// 只扫描单个插件程序集。ModuleCode = 程序集名。
        /// </summary>
        public ScannedModuleDto? ScanAssembly(Assembly assembly)
        {
            if (assembly == null) return null;

            using var _ = ACLPlugins.Abstractions.Localization.UiText.UseCulture(ACLPlugins.Abstractions.Localization.UiText.DefaultCulture);

            var assemblyName = assembly.GetName().Name ?? string.Empty;
            var manifest = assembly.GetCustomAttribute<ManifestAttribute>();
            var isRuntime = string.Equals(assemblyName, "ACLPlugins.Runtime", StringComparison.Ordinal);
            if (manifest == null && !isRuntime) return null;

            var pluginId = !string.IsNullOrWhiteSpace(manifest?.Id) ? manifest!.Id : assemblyName;
            var pageViews = ScanViewsInAssembly(assembly);
            var customViews = ScanCustomAppResourcesInAssembly(assembly);
            foreach (var cv in customViews) MergeView(pageViews, cv);

            var tags = manifest?.Tags != null && manifest.Tags.Length > 0
                ? string.Join(",", manifest.Tags)
                : null;

            return new ScannedModuleDto
            {
                ModuleCode = assemblyName,
                PluginId = pluginId,
                DisplayName = isRuntime
                    ? "运行时"
                    : (string.IsNullOrWhiteSpace(manifest?.Name) ? assemblyName : manifest!.Name),
                Tags = tags,
                Description = isRuntime ? "宿主运行时端点（数据网关、会话、字段）" : manifest?.Description,
                SortOrder = isRuntime ? 0 : (manifest?.Order ?? 0),
                PageViews = pageViews,
                Routes = RoutesFor(assembly, assemblyName, pluginId)
            };
        }

        public ScannedModuleDto? ScanModule(string moduleCode)
        {
            if (string.IsNullOrWhiteSpace(moduleCode)) return null;

            var assembly = PluginAssemblyCatalog.EnumerateAssemblies()
                .Where(IsPluginAssembly)
                .FirstOrDefault(a => string.Equals(a.GetName().Name, moduleCode, StringComparison.Ordinal));

            return assembly == null ? null : ScanAssembly(assembly);
        }

        private static bool IsPluginAssembly(Assembly assembly)
        {
            var name = assembly.GetName().Name ?? string.Empty;
            return name.StartsWith("ACLPlugins.", StringComparison.Ordinal)
                && !string.Equals(name, "ACLPlugins.Core", StringComparison.Ordinal)
                && !string.Equals(name, "ACLPlugins.Host", StringComparison.Ordinal)
                && !name.StartsWith("ACLPlugins.Tests", StringComparison.Ordinal);
        }

        private List<ScannedPageViewDto> ScanViewsInAssembly(Assembly assembly)
        {
            var definitions = _pages?.GetViews(assembly);
            if (definitions != null)
                return definitions.Select(meta => MapView(meta, PermissionCodes.ModuleFromAssembly(assembly)))
                    .GroupBy(v => v.ViewCode, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                    .OrderBy(v => v.ViewCode, StringComparer.Ordinal).ToList();
            Type[] types;
            types = GetCatalogTypes(assembly);

            var views = new List<ScannedPageViewDto>();
            foreach (var type in types)
            {
                if (type.IsAbstract || GetWebViewConfigBase(type) == null) continue;

                try
                {
                    var instance = Activator.CreateInstance(type);
                    if (instance is IPageViewServiceAware aware)
                    {
                        var sp = PageViewLocator.ServiceProviderAccessor?.Invoke()
                                 ?? ACLPlugins.Abstractions.AppServices.Current;
                        if (sp != null) aware.AttachServices(sp);
                    }

                    var buildMethod = type.GetMethod("Build") ?? type.BaseType?.GetMethod("Build");
                    if (buildMethod == null) continue;

                    var meta = (EntityViewMeta)buildMethod.Invoke(instance, null)!;
                    views.Add(MapView(meta, PermissionCodes.ModuleFromAssembly(assembly)));
                }
                catch (Exception ex)
                {
                    throw ScanFailure(assembly, type, ex);
                }
            }

            return views
                .GroupBy(v => v.ViewCode, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(v => v.ViewCode, StringComparer.Ordinal)
                .ToList();
        }

        private static List<ScannedPageViewDto> ScanCustomAppResourcesInAssembly(Assembly assembly)
        {
            Type[] types;
            types = GetCatalogTypes(assembly);

            var views = new List<ScannedPageViewDto>();
            var providerTypes = types.Where(t => !t.IsAbstract && typeof(IAppResourceProvider).IsAssignableFrom(t));

            foreach (var pType in providerTypes)
            {
                try
                {
                    var provider = (IAppResourceProvider)Activator.CreateInstance(pType)!;
                    foreach (var res in provider.GetResources())
                    {
                        // 元数据页面由 PageViewConfig 扫描；自定义入口即使没有按钮也必须收录。
                        // EntityType 仅描述关联实体，不决定页面是否为自定义页面。
                        if (res.PageType != PageType.MetaPage || res.CustomActions?.Count > 0)
                        {
                            if (string.IsNullOrWhiteSpace(res.Code))
                                throw new InvalidOperationException("AppResource.Code must not be empty.");
                            var view = new ScannedPageViewDto
                            {
                                ViewCode = res.Code,
                                DisplayName = res.Name,
                                ResourceKind = "Page"
                            };

                            int sort = 0;
                            var moduleKey = PermissionCodes.ModuleFromAssembly(assembly);
                            foreach (var act in PageActionAccess.GetActions(res))
                            {
                                if (string.IsNullOrWhiteSpace(act.Key))
                                    throw new InvalidOperationException($"AppResource '{res.Code}' has an empty action key.");
                                view.Buttons.Add(new ScannedButtonDto
                                {
                                    ButtonCode = PageActionAccess.GetPermissionCode(moduleKey, res, act),
                                    DisplayName = string.IsNullOrWhiteSpace(act.Label) ? act.Key : act.Label,
                                    Icon = act.Icon,
                                    SortOrder = sort++
                                });
                            }

                            MergeView(views, view);
                        }
                    }
                }
                catch (Exception ex)
                {
                    throw ScanFailure(assembly, pType, ex);
                }
            }

            return views;
        }

        // A partial scan is not an authoritative catalog. Fail before synchronization
        // can interpret an undiscovered resource as a deletion.
        private static Type[] GetCatalogTypes(Assembly assembly)
        {
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                var details = string.Join("; ", ex.LoaderExceptions
                    .Where(e => e != null).Select(e => e!.Message));
                throw new InvalidOperationException(
                    $"Permission catalog scan failed for '{assembly.GetName().Name}': {details}", ex);
            }
        }

        private static InvalidOperationException ScanFailure(Assembly assembly, Type type, Exception error)
        {
            var cause = error is TargetInvocationException invocation && invocation.InnerException != null
                ? invocation.InnerException : error;
            return new InvalidOperationException(
                $"Permission catalog scan failed for '{assembly.GetName().Name}', source '{type.FullName}': {cause.Message}", cause);
        }

        private static void MergeView(List<ScannedPageViewDto> views, ScannedPageViewDto incoming)
        {
            var existing = views.FirstOrDefault(v =>
                string.Equals(v.ViewCode, incoming.ViewCode, StringComparison.OrdinalIgnoreCase)
                && string.Equals(v.ResourceKind, incoming.ResourceKind, StringComparison.Ordinal));
            if (existing == null)
            {
                incoming.Buttons = incoming.Buttons.GroupBy(b => b.ButtonCode, StringComparer.Ordinal)
                    .Select(g => g.First()).ToList();
                views.Add(incoming);
                return;
            }

            foreach (var button in incoming.Buttons)
                if (!existing.Buttons.Any(b => b.ButtonCode == button.ButtonCode))
                    existing.Buttons.Add(button);
        }

        private static Type? GetWebViewConfigBase(Type type)
        {
            var current = type.BaseType;
            while (current != null && current != typeof(object))
            {
                if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(PageViewConfig<>))
                    return current;
                current = current.BaseType;
            }
            return null;
        }

        private static ScannedPageViewDto MapView(EntityViewMeta meta, string moduleKey)
        {
            var entityName = string.IsNullOrWhiteSpace(meta.EntityName) ? "Unknown" : meta.EntityName;
            if (string.IsNullOrWhiteSpace(moduleKey) && !string.IsNullOrWhiteSpace(meta.ModuleKey))
            {
                moduleKey = meta.ModuleKey;
            }
            if (string.IsNullOrWhiteSpace(moduleKey)) moduleKey = PermissionCodes.ModuleRuntime;

            var viewCode = string.IsNullOrWhiteSpace(meta.ViewCode) ? entityName : meta.ViewCode;
            var view = new ScannedPageViewDto
            {
                ViewCode = viewCode,
                DisplayName = string.IsNullOrWhiteSpace(meta.DomainName) ? viewCode : meta.DomainName!,
                ResourceKind = meta.IsPart ? "Part" : "Page"
            };

            var sort = 0;
            foreach (var cmd in meta.Commands)
            {
                var verb = NormalizeVerb(cmd, entityName);
                if (string.IsNullOrWhiteSpace(verb)) continue;

                var code = !string.IsNullOrWhiteSpace(cmd.PermissionCode)
                    ? cmd.PermissionCode
                    : PermissionCodes.ForAction(moduleKey, entityName, verb);

                view.Buttons.Add(new ScannedButtonDto
                {
                    ButtonCode = code,
                    DisplayName = CatalogDisplayName(cmd, verb),
                    Icon = cmd.Icon,
                    SortOrder = sort++,
                    Description = cmd.Description
                });
            }

            if (!meta.IsPart)
            {
                var viewPerm = PermissionCodes.ForAction(moduleKey, viewCode, "View");
                if (!view.Buttons.Any(b => b.ButtonCode.Equals(viewPerm, StringComparison.Ordinal)))
                {
                    view.Buttons.Insert(0, new ScannedButtonDto
                    {
                        ButtonCode = viewPerm,
                        DisplayName = "进入页面",
                        SortOrder = -1
                    });
                }
            }

            view.Buttons = view.Buttons
                .GroupBy(b => b.ButtonCode, StringComparer.Ordinal)
                .Select(g => g.First())
                .ToList();

            return view;
        }

        /// <summary>
        /// 授权树用业务动作名。工具栏「保存」对应权限「修改」，避免多出一个保存授权项。
        /// </summary>
        private static string CatalogDisplayName(EntityCommandMeta cmd, string verb)
        {
            if (string.Equals(cmd.BuiltInAction, "SaveData", StringComparison.OrdinalIgnoreCase)
                || string.Equals(verb, "Save", StringComparison.OrdinalIgnoreCase))
            {
                return "修改";
            }

            if (verb == "Export") return "导出";

            return string.IsNullOrWhiteSpace(cmd.Label) ? verb : cmd.Label;
        }

        private static string NormalizeVerb(EntityCommandMeta cmd, string entityName)
        {
            if (!string.IsNullOrEmpty(cmd.BuiltInAction))
            {
                return cmd.BuiltInAction switch
                {
                    "AddRow" => "Add",
                    "SaveData" => "Save",
                    "DeleteRow" => "Delete",
                    "ExportData" or "ExportSelected" or "ExportAll" or "ExportCurrentPage" => "Export",
                    _ => cmd.BuiltInAction
                };
            }

            var code = cmd.Code ?? string.Empty;
            if (string.IsNullOrWhiteSpace(code)) return string.Empty;

            var segment = code.Contains('.') ? code[(code.LastIndexOf('.') + 1)..] : code;

            if (segment.StartsWith(entityName + "_", StringComparison.OrdinalIgnoreCase))
                segment = segment[(entityName.Length + 1)..];
            else if (segment.Contains('_'))
                segment = segment[(segment.IndexOf('_') + 1)..];

            if (segment.EndsWith("Handler", StringComparison.Ordinal))
                segment = segment[..^"Handler".Length];

            return segment;
        }
    }
}

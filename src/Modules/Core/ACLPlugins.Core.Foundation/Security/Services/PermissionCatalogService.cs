using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.Security.Services
{
    /// <summary>
    /// 权限目录：模块 → 资源（Page / Part / Api / Ai）→ 动作。只读模块目录表：
    /// 页面和按钮取 SYS_PAGE_VIEW / SYS_VIEW_COMMAND，接口取 SYS_MODULE_API，AI 工具取 SYS_MODULE_AI_TOOL。
    /// 表里没有的（还没扫描的插件）不出现在授权页，先去模块定义里点扫描。
    /// </summary>
    public sealed class PermissionCatalogService : IPermissionCatalog
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public PermissionCatalogService(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public async Task<IReadOnlyList<PermissionCatalogNode>> GetTreeAsync()
        {
            List<SysModule> stored;
            using (var scope = _scopeFactory.CreateScope())
            {
                stored = await scope.ServiceProvider.GetRequiredService<ModuleDefinitionService>().GetModuleTreeAsync();
            }

            var modules = new Dictionary<string, PermissionCatalogNode>(StringComparer.OrdinalIgnoreCase);
            var pageActionCodes = new HashSet<string>(StringComparer.Ordinal);

            foreach (var module in stored)
            {
                // 视图表里的旧 Api/Ai 视图跳过：接口和 AI 只从专表来。
                AppendScannedModule(modules, pageActionCodes, ToScanned(module), skipRoutedResources: true);
            }

            foreach (var module in stored)
            {
                AppendStoredApisAndTools(modules, pageActionCodes, module);
            }

            IReadOnlyList<PermissionCatalogNode> tree = modules.Values
                .OrderBy(m => m.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return tree;
        }

        private static ScannedModuleDto ToScanned(SysModule module)
        {
            return new ScannedModuleDto
            {
                ModuleCode = module.ModuleCode,
                PluginId = module.ModuleCode,
                DisplayName = module.DisplayName,
                Description = module.Description,
                SortOrder = module.SortOrder,
                PageViews = module.PageViews.Select(v => new ScannedPageViewDto
                {
                    ViewCode = v.ViewCode,
                    DisplayName = v.DisplayName,
                    SortOrder = v.SortOrder,
                    Description = v.Description,
                    ResourceKind = string.IsNullOrWhiteSpace(v.ResourceKind) ? "Page" : v.ResourceKind,
                    Buttons = v.Buttons.Select(b => new ScannedButtonDto
                    {
                        ButtonCode = b.ButtonCode,
                        DisplayName = b.DisplayName,
                        Icon = b.Icon,
                        SortOrder = b.SortOrder,
                        Description = b.Description
                    }).ToList()
                }).ToList()
            };
        }

        private static void AppendScannedModule(
            Dictionary<string, PermissionCatalogNode> modules,
            HashSet<string> pageActionCodes,
            ScannedModuleDto scanned,
            bool skipRoutedResources = false)
        {
            var moduleKey = ResolveModuleKey(scanned);
            var moduleNode = GetOrAddModule(modules, moduleKey, scanned.DisplayName, scanned.ModuleCode);

            foreach (var page in scanned.PageViews)
            {
                if (page.ResourceKind is not ("Page" or "Part" or "Api" or "Ai")) continue;
                var buttonCodes = page.Buttons
                    .Select(b => b.ButtonCode)
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .ToList();
                var isAi = string.Equals(page.ResourceKind, "Ai", StringComparison.OrdinalIgnoreCase);
                var isApi = !isAi && string.Equals(page.ResourceKind, "Api", StringComparison.OrdinalIgnoreCase);
                var isPart = !isAi && string.Equals(page.ResourceKind, "Part", StringComparison.OrdinalIgnoreCase);
                if (skipRoutedResources && (isAi || isApi))
                {
                    continue;
                }

                var resourceKey = isAi
                    ? $"ai:{moduleKey}:{page.ViewCode}"
                    : isApi
                        ? $"api:{moduleKey}:{page.ViewCode}"
                        : isPart
                            ? $"part:{moduleKey}:{page.ViewCode}"
                            : $"page:{moduleKey}:{page.ViewCode}";

                var pageNode = new PermissionCatalogNode
                {
                    Key = resourceKey,
                    Title = ACLPlugins.Abstractions.Localization.UiText.T(string.IsNullOrWhiteSpace(page.DisplayName) ? page.ViewCode : page.DisplayName),
                    Code = page.ViewCode,
                    Type = isAi ? "Ai" : isApi ? "Api" : isPart ? "Part" : "Page"
                };

                if (!isAi && !isApi && !isPart)
                {
                    EnsureViewAction(pageNode, moduleKey, page.ViewCode, pageActionCodes);
                }

                foreach (var btn in page.Buttons.OrderBy(b => b.SortOrder))
                {
                    if (string.IsNullOrWhiteSpace(btn.ButtonCode)) continue;
                    pageActionCodes.Add(btn.ButtonCode);
                    if (pageNode.Children.Any(c => c.Code.Equals(btn.ButtonCode, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    var title = string.IsNullOrWhiteSpace(btn.DisplayName)
                        ? btn.ButtonCode
                        : ACLPlugins.Abstractions.Localization.UiText.T(btn.DisplayName);
                    pageNode.Children.Add(new PermissionCatalogNode
                    {
                        Key = $"action:{btn.ButtonCode}",
                        Title = title,
                        Code = btn.ButtonCode,
                        Type = "Action",
                        Description = btn.Description
                    });
                }

                moduleNode.Children.Add(pageNode);
            }
        }

        /// <summary>接口 / AI 工具目录里的一条动作，来自接口表或 AI 工具表。</summary>
        private readonly record struct RouteEntry(
            string ModuleKey,
            string? ModuleCode,
            bool IsAi,
            string ServiceName,
            string Title,
            string Code,
            string HttpMethod,
            string FullPath);

        private static void AppendStoredApisAndTools(
            Dictionary<string, PermissionCatalogNode> modules,
            HashSet<string> pageActionCodes,
            SysModule module)
        {
            var moduleKey = PermissionCodes.NormalizeModule(module.ModuleCode);
            if (string.IsNullOrEmpty(moduleKey)) moduleKey = PermissionCodes.ModuleRuntime;

            // AI 工具先挂，标题用工具的提示标题 / 说明。
            foreach (var tool in module.AiTools.OrderBy(t => t.SortOrder))
            {
                var title = FirstNonEmpty(tool.PromptTitle, tool.ToolDescription, tool.ToolName);
                AppendRouteEntry(modules, pageActionCodes, new RouteEntry(
                    moduleKey, module.ModuleCode, true, tool.ServiceName, title,
                    tool.PermissionCode ?? string.Empty, tool.HttpMethod, tool.FullPath));
            }

            // 接口只列需要权限码的，一律挂在「接口」下；「AI」分组只从 AI 工具表来。
            // AI 工具用的就是所在接口的权限码，已作为 AI 工具出现过的码按码去重，不会重复。
            foreach (var api in module.Apis.OrderBy(a => a.SortOrder))
            {
                if (!string.Equals(api.AuthMode, "Permission", StringComparison.Ordinal)) continue;
                AppendRouteEntry(modules, pageActionCodes, new RouteEntry(
                    moduleKey, module.ModuleCode, false, api.ServiceName,
                    string.IsNullOrWhiteSpace(api.Description) ? api.MethodName : api.Description!,
                    api.PermissionCode ?? string.Empty, api.HttpMethod, api.FullPath));
            }
        }

        /// <summary>
        /// 把一条接口 / AI 动作挂到 模块 → {api|ai}:{模块}:{服务} 节点下。
        /// 权限码已出现过（页面按钮、或更早的一条）就跳过，按序号比较、区分大小写。
        /// Description 固定为 "{方法} {路径}"，授权弹窗从这里解析路径。
        /// </summary>
        private static void AppendRouteEntry(
            Dictionary<string, PermissionCatalogNode> modules,
            HashSet<string> pageActionCodes,
            RouteEntry e)
        {
            if (string.IsNullOrWhiteSpace(e.Code)) return;
            if (pageActionCodes.Contains(e.Code)) return;

            var moduleNode = GetOrAddModule(modules, e.ModuleKey, e.ModuleKey, e.ModuleCode);
            var resourceKey = $"{(e.IsAi ? "ai" : "api")}:{e.ModuleKey}:{e.ServiceName}";
            var resourceNode = moduleNode.Children.FirstOrDefault(c => c.Key == resourceKey);
            if (resourceNode == null)
            {
                resourceNode = new PermissionCatalogNode
                {
                    Key = resourceKey,
                    Title = string.IsNullOrWhiteSpace(e.ServiceName) ? (e.IsAi ? "AI" : "API") : e.ServiceName,
                    Code = e.ServiceName,
                    Type = e.IsAi ? "Ai" : "Api"
                };
                moduleNode.Children.Add(resourceNode);
            }

            resourceNode.Children.Add(new PermissionCatalogNode
            {
                Key = $"action:{e.Code}",
                Title = e.Title,
                Code = e.Code,
                Type = "Action",
                Description = $"{e.HttpMethod} {e.FullPath}"
            });
            pageActionCodes.Add(e.Code);
        }

        private static string FirstNonEmpty(params string?[] values)
        {
            foreach (var v in values)
            {
                if (!string.IsNullOrWhiteSpace(v)) return v!;
            }
            return string.Empty;
        }

        private static string ResolveModuleKey(ScannedModuleDto scanned)
        {
            if (!string.IsNullOrWhiteSpace(scanned.PluginId))
            {
                return PermissionCodes.NormalizeModule(scanned.PluginId);
            }
            return PermissionCodes.NormalizeModule(scanned.ModuleCode);
        }

        private static PermissionCatalogNode GetOrAddModule(
            Dictionary<string, PermissionCatalogNode> modules,
            string moduleKey,
            string title,
            string? code)
        {
            if (modules.TryGetValue(moduleKey, out var existing)) return existing;
            var node = new PermissionCatalogNode
            {
                Key = $"module:{moduleKey}",
                Title = ACLPlugins.Abstractions.Localization.UiText.T(string.IsNullOrWhiteSpace(title) ? moduleKey : title),
                Code = string.IsNullOrWhiteSpace(code) ? moduleKey : code,
                Type = "Module"
            };
            modules[moduleKey] = node;
            return node;
        }

        private static void EnsureViewAction(PermissionCatalogNode pageNode, string moduleKey, string viewCode, HashSet<string> pageActionCodes)
        {
            var viewCodePerm = PermissionCodes.ForAction(moduleKey, viewCode, "View");
            if (pageNode.Children.Any(c => c.Code.Equals(viewCodePerm, StringComparison.Ordinal)))
            {
                return;
            }

            pageActionCodes.Add(viewCodePerm);
            pageNode.Children.Insert(0, new PermissionCatalogNode
            {
                Key = $"action:{viewCodePerm}",
                Title = ACLPlugins.Abstractions.Localization.UiText.T("进入页面"),
                Code = viewCodePerm,
                Type = "Action"
            });
        }
    }
}

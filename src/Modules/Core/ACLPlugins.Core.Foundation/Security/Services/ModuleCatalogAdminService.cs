using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.Security.Services
{
    /// <summary>
    /// Foundation 对 <see cref="IModuleCatalogAdmin"/> 的实现：封装扫描与目录持久化，对外只暴露 DTO。
    /// </summary>
    public sealed class ModuleCatalogAdminService : IModuleCatalogAdmin
    {
        private readonly ModuleDefinitionService _definitions;
        private readonly ModuleScanService _scan;

        public ModuleCatalogAdminService(ModuleDefinitionService definitions, ModuleScanService scan)
        {
            _definitions = definitions;
            _scan = scan;
        }

        public async Task<IReadOnlyList<ModuleCatalogModuleDto>> GetTreeAsync()
        {
            var modules = await _definitions.GetModuleTreeAsync();
            return modules.Select(MapModule).ToList();
        }

        public async Task<ModuleCatalogModuleDto?> GetByIdAsync(long moduleId)
        {
            var module = await _definitions.GetModuleByIdAsync(moduleId);
            if (module == null) return null;

            _ = module.PageViews;
            foreach (var view in module.PageViews)
            {
                _ = view.Buttons;
            }
            _ = module.Apis;
            _ = module.AiTools;

            return MapModule(module);
        }

        public async Task<ModuleCatalogSyncResultDto> ScanAndSyncAllAsync()
        {
            var scanned = _scan.ScanAll();
            var result = await _definitions.SyncAllModulesAsync(scanned);
            return MapResult(result);
        }

        public async Task<ModuleCatalogSyncResultDto> SyncModuleAsync(long moduleId)
        {
            var module = await _definitions.GetModuleByIdAsync(moduleId)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException("模块不存在");

            var scanned = _scan.ScanModule(module.ModuleCode)
                ?? throw new InvalidOperationException($"模块 {module.ModuleCode} 未加载或缺少 Manifest 清单");

            // 与全量扫描同一条路径：视图/按钮、API、AI 工具一起同步
            var result = await _definitions.SyncScannedModuleAsync(scanned);
            return MapResult(result);
        }

        private static ModuleCatalogModuleDto MapModule(SysModule module)
        {
            return new ModuleCatalogModuleDto
            {
                Id = module.Id,
                ModuleCode = module.ModuleCode,
                DisplayName = string.IsNullOrWhiteSpace(module.DisplayName)
                    ? module.ModuleCode
                    : ACLPlugins.Abstractions.Localization.UiText.T(module.DisplayName),
                Tags = module.Tags,
                Platform = module.Platform,
                IsBuiltIn = module.IsBuiltIn,
                IsEnabled = module.IsEnabled,
                SortOrder = module.SortOrder,
                Description = string.IsNullOrWhiteSpace(module.Description)
                    ? module.Description
                    : ACLPlugins.Abstractions.Localization.UiText.T(module.Description),
                PageViews = module.PageViews.Select(v => new ModuleCatalogPageDto
                {
                    Id = v.Id,
                    ViewCode = v.ViewCode,
                    DisplayName = string.IsNullOrWhiteSpace(v.DisplayName)
                        ? v.ViewCode
                        : ACLPlugins.Abstractions.Localization.UiText.T(v.DisplayName),
                    SortOrder = v.SortOrder,
                    Description = string.IsNullOrWhiteSpace(v.Description)
                        ? v.Description
                        : ACLPlugins.Abstractions.Localization.UiText.T(v.Description),
                    ResourceKind = string.IsNullOrWhiteSpace(v.ResourceKind) ? "Page" : v.ResourceKind,
                    Buttons = v.Buttons.Select(b => new ModuleCatalogButtonDto
                    {
                        Id = b.Id,
                        ButtonCode = b.ButtonCode,
                        DisplayName = string.IsNullOrWhiteSpace(b.DisplayName)
                            ? b.ButtonCode
                            : ACLPlugins.Abstractions.Localization.UiText.T(b.DisplayName),
                        Icon = b.Icon,
                        IsEnabled = b.IsEnabled,
                        SortOrder = b.SortOrder,
                        Description = string.IsNullOrWhiteSpace(b.Description)
                            ? b.Description
                            : ACLPlugins.Abstractions.Localization.UiText.T(b.Description)
                    }).ToList()
                }).ToList(),
                Apis = module.Apis.OrderBy(a => a.SortOrder).Select(a => new ModuleCatalogApiDto
                {
                    Id = a.Id,
                    ServiceName = a.ServiceName,
                    MethodName = a.MethodName,
                    HttpMethod = a.HttpMethod,
                    FullPath = a.FullPath,
                    Description = a.Description,
                    AuthMode = a.AuthMode,
                    PermissionCode = a.PermissionCode
                }).ToList(),
                AiTools = module.AiTools.OrderBy(t => t.SortOrder).Select(t => new ModuleCatalogAiToolDto
                {
                    Id = t.Id,
                    ToolName = t.ToolName,
                    ToolDescription = t.ToolDescription,
                    PromptTitle = t.PromptTitle,
                    ConfirmBeforeExecute = t.ConfirmBeforeExecute,
                    HttpMethod = t.HttpMethod,
                    FullPath = t.FullPath,
                    PermissionCode = t.PermissionCode
                }).ToList()
            };
        }

        private static ModuleCatalogSyncResultDto MapResult(ModuleSyncResult result)
        {
            return new ModuleCatalogSyncResultDto
            {
                ModulesAdded = result.ModulesAdded,
                ModulesUpdated = result.ModulesUpdated,
                ViewsAdded = result.ViewsAdded,
                ViewsUpdated = result.ViewsUpdated,
                ViewsDeleted = result.ViewsDeleted,
                ButtonsAdded = result.ButtonsAdded,
                ButtonsUpdated = result.ButtonsUpdated,
                ButtonsDeleted = result.ButtonsDeleted,
                ApisAdded = result.ApisAdded,
                ApisUpdated = result.ApisUpdated,
                ApisDeleted = result.ApisDeleted,
                AiToolsAdded = result.AiToolsAdded,
                AiToolsUpdated = result.AiToolsUpdated,
                AiToolsDeleted = result.AiToolsDeleted
            };
        }
    }
}

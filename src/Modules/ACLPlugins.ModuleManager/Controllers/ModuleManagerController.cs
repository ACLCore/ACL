using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Security;

namespace ACLPlugins.ModuleManager.Controllers
{
    /// <summary>
    /// 模块定义管理 API 端点。
    /// 通过 <see cref="IModuleCatalogAdmin"/> 协作，不依赖 Foundation 具体类型。
    /// </summary>
    [ApiRoute(BasePath = "/api/module-manager", Name = "ModuleManager", Description = "模块定义管理端点")]
    public class ModuleManagerController : ApiEndpoint
    {
        private IModuleCatalogAdmin? _catalog;

        private IModuleCatalogAdmin Catalog =>
            _catalog ??= FindService<IModuleCatalogAdmin>()
                ?? throw new InvalidOperationException("IModuleCatalogAdmin 未注册（需要 Core.Foundation）");

        public ModuleManagerController() { }

        public ModuleManagerController(IModuleCatalogAdmin catalog)
        {
            _catalog = catalog;
        }

        /// <summary>
        /// 获取完整的模块树（Module → PageView → Button，以及 Apis / AiTools）。
        /// 示例：GET /api/module-manager/tree
        /// </summary>
        [ApiFunction(Route = "/tree", Method = "GET", Description = "获取完整的模块树", Permission = PermissionCodes.ModuleView)]
        public async Task<ApiResponse<List<object>>> GetModuleTree()
        {
            var modules = await Catalog.GetTreeAsync();

            var tree = modules.Select(m => (object)new
            {
                m.Id,
                m.ModuleCode,
                m.DisplayName,
                m.Tags,
                m.Platform,
                m.IsBuiltIn,
                m.IsEnabled,
                m.SortOrder,
                m.Description,
                PageViews = m.PageViews.Select(v => new
                {
                    v.Id,
                    v.ViewCode,
                    v.DisplayName,
                    v.SortOrder,
                    v.Description,
                    v.ResourceKind,
                    Buttons = v.Buttons.Select(b => new
                    {
                        b.Id,
                        b.ButtonCode,
                        b.DisplayName,
                        b.Icon,
                        b.IsEnabled,
                        b.SortOrder,
                        b.Description
                    }).ToList()
                }).ToList(),
                m.Apis,
                m.AiTools
            }).ToList();

            return Ok(tree);
        }

        /// <summary>
        /// 扫描所有已加载的插件模块，同步 模块-视图-按钮 权限目录。
        /// 示例：POST /api/module-manager/scan
        /// </summary>
        [ApiFunction(Route = "/scan", Method = "POST", Description = "扫描所有模块并同步", Permission = PermissionCodes.ModuleScan)]
        public async Task<ApiResponse<object>> ScanAndSyncAll()
        {
            var result = await Catalog.ScanAndSyncAllAsync();
            return Ok<object>(new { success = true, result });
        }

        /// <summary>
        /// 重新扫描并同步指定模块的视图与按钮。
        /// 示例：POST /api/module-manager/sync/{moduleId}
        /// </summary>
        [ApiFunction(Route = "/sync/{moduleId}", Method = "POST", Description = "重新扫描并同步指定模块", Permission = PermissionCodes.ModuleScan)]
        public async Task<ApiResponse<object>> SyncSingleModule(long moduleId)
        {
            var module = await Catalog.GetByIdAsync(moduleId);
            if (module == null)
                return Fail<object>($"模块 ID={moduleId} 不存在", KnownErrorCodes.NotFound);

            var result = await Catalog.SyncModuleAsync(moduleId);
            return Ok<object>(new { success = true, result });
        }
    }
}

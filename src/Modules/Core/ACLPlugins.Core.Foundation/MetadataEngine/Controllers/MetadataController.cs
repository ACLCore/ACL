using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Security;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Foundation.MetadataEngine.Controllers
{
    /// <summary>
    /// 系统元数据与 UI 配置引擎端点。
    /// 统一承载：
    /// 1. 实体 UI 视图元数据 (GET /api/meta/{entityName}/ui)
    /// 2. 运行时 AssemblyLoadContext 隔离诊断 (GET /api/meta/alcs)
    /// </summary>
    [ApiRoute(BasePath = "/api/meta", Name = "Metadata", Description = "系统元数据与 UI 配置引擎端点")]
    public class MetadataController : ApiEndpoint
    {
        private ACLPlugins.UI.Definition.IGridLayoutRegistry? _registry;
        private ACLPlugins.UI.Definition.IGridLayoutRegistry Registry => _registry ??= (FindService<ACLPlugins.UI.Definition.IGridLayoutRegistry>() ?? new ACLPlugins.UI.Definition.GridLayoutRegistry());

        public MetadataController() { }

        public MetadataController(ACLPlugins.UI.Definition.IGridLayoutRegistry registry)
        {
            _registry = registry;
        }

        /// <summary>
        /// 获取指定实体的 UI 视图元数据配置（前端 AclPageRenderer 渲染入口）
        /// 示例：GET /api/meta/SysModule/ui
        /// </summary>
        [ApiFunction(Route = "/{entityName}/ui", Method = "GET", Description = "获取指定实体的 UI 视图元数据配置", CheckPermission = false)]
        public async Task<ApiResponse<EntityViewMeta>> GetEntityViewConfig(string entityName)
        {
            var meta = PageViewLocator.Locate(entityName);
            if (meta == null)
            {
                { Logger.LogWarning("[Metadata] 未找到视图配置 WebViewConfig<{Entity}>", entityName); return Fail<EntityViewMeta>("页面配置不存在。", KnownErrorCodes.NotFound); }
            }

            var user = FindService<ICurrentUserService>();
            var viewResource = string.IsNullOrWhiteSpace(meta.ViewCode) ? meta.EntityName : meta.ViewCode;
            if (!meta.IsPart)
            {
                var viewCode = PermissionCodes.ForAction(meta.ModuleKey, viewResource, "View");
                if (user == null || !await user.HasPermissionAsync(viewCode))
                {
                    throw ACLPlugins.Abstractions.Routing.ForbiddenException.NoPermission(viewCode, viewResource);
                }
            }

            var filtered = await CommandToolbarVisibility.FilterForUserAsync(meta, user);
            return Ok(filtered);
        }

        /// <summary>
        /// 获取当前存活的 AssemblyLoadContext 列表（热插拔诊断）
        /// 示例：GET /api/meta/alcs
        /// </summary>
        [ApiFunction(Route = "/alcs", Method = "GET", Description = "获取当前存活的 AssemblyLoadContext 列表")]
        public ApiResponse<object> GetAliveAlcs()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();

            var alcs = System.Runtime.Loader.AssemblyLoadContext.All
                .Select(alc => new { Name = alc.Name, Assemblies = alc.Assemblies.Count() })
                .ToList();

            return Ok<object>(alcs);
        }
    }
}

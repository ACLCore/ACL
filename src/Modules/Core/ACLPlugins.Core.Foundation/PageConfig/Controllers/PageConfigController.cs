using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.PageConfig;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Foundation.PageConfig.Models;
using ACLPlugins.Core.Foundation.PageConfig.Services;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.Data;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.PageConfig.Controllers
{
    /// <summary>
    /// 页面发号 API。权限与 DataOperations 一致：主体是实体，不是 pageCode。占号需要实体 Add。
    /// 批量打码走 <c>/api/CodeRule/generate-batch</c>，不在此重复一层。
    /// </summary>
    [ApiRoute(BasePath = "/api/page-config", Name = "PageConfig", Description = "页面业务配置")]
    public class PageConfigController : ApiEndpoint
    {
        [ApiFunction(Route = "/generate-no", Method = "POST", Description = "按页面规则生成流水号", CheckPermission = false)]
        public async Task<ApiResponse<BillNoDto>> GenerateNo(string entityName, string? pageCode = null)
        {
            var denied = await DenyUnlessEntityAsync(entityName, "Add");
            if (denied != null) return denied;

            var ctx = ResolveContext(pageCode, entityName);
            var dto = new BillNoDto { PropertyName = ctx.PropertyName };
            if (string.IsNullOrWhiteSpace(ctx.PageCode) || string.IsNullOrWhiteSpace(ctx.PropertyName))
                return Fail<BillNoDto>("当前页面未声明单号字段，请在 UsePageConfig 中 RegisterNumberRule");

            var effectiveOrgId = FindService<ICurrentUserService>()?.OrgId;
            var svc = GetService<IPageConfigService>();
            dto.Value = await svc.GenerateNoAsync(ctx.PageCode, ctx.ConfigKey, effectiveOrgId) ?? string.Empty;
            return Ok(dto);
        }

        private async Task<ApiResponse<BillNoDto>?> DenyUnlessEntityAsync(string? entityName, string action)
        {
            if (string.IsNullOrWhiteSpace(entityName))
                return Fail<BillNoDto>("entityName 必填");
            if (!EntityRegistry.ContainsEntity(entityName))
                { Logger.LogWarning("[PageConfig] 实体 {Entity} 未注册", entityName); return Fail<BillNoDto>("页面配置不存在。", ACLPlugins.Abstractions.Routing.KnownErrorCodes.NotFound); }

            var user = FindService<ICurrentUserService>();
            if (user == null || string.IsNullOrWhiteSpace(user.UserId))
                return Fail<BillNoDto>("未登录或会话已失效");

            var perm = EntityPermission.For(entityName, action);
            if (!await user.HasPermissionAsync(perm))
                throw ACLPlugins.Abstractions.Routing.ForbiddenException.NoPermission(perm, entityName);

            return null;
        }

        private static FillContext ResolveContext(string? pageCode, string? entityName)
        {
            var resolved = PageConfigPageCodeResolver.Resolve(pageCode, entityName);
            if (string.IsNullOrWhiteSpace(resolved))
                return new FillContext(string.Empty, string.Empty, "OrderNoRule");

            var def = PageConfigRegistry.GetDefinitions(resolved)
                .FirstOrDefault(d => string.Equals(d.ConfigType,
                    PageConfigConstants.TypeNumberRule, StringComparison.OrdinalIgnoreCase));
            if (def == null || string.IsNullOrWhiteSpace(def.TargetProperty))
                return new FillContext(resolved, string.Empty, def?.ConfigKey ?? "OrderNoRule");

            return new FillContext(resolved, PageConfigNaming.ToCamelCase(def.TargetProperty), def.ConfigKey);
        }

        private readonly record struct FillContext(string PageCode, string PropertyName, string ConfigKey);
    }
}

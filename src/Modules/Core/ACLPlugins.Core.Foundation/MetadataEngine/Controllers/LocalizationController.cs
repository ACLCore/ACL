using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Localization;
using Microsoft.AspNetCore.Http;

namespace ACLPlugins.Core.Foundation.MetadataEngine.Controllers;

/// <summary>
/// 前端多语言词典端点（GET /api/i18n/catalog?plugin=）。
/// 返回按「Host 公共 → 全局插件 → 指定插件覆盖」预合并的当前语言词典与 ETag。
/// </summary>
[ApiRoute(BasePath = "/api/i18n", Name = "Localization", Description = "前端多语言词典端点")]
public sealed class LocalizationController : ApiEndpoint
{
    [ApiFunction(Route = "/catalog", Method = "GET", Description = "获取当前语言的合并词典", CheckPermission = false, AllowAnonymous = true)]
    public ApiResponse<IReadOnlyDictionary<string, string>> GetCatalog(string? plugin = null)
    {
        var registry = FindService<PoCatalogRegistry>();
        var culture = CultureInfo.CurrentUICulture.Name;
        var merged = registry != null
            ? registry.GetCatalog(culture, plugin)
            : MergedCatalog.Empty;

        var http = FindService<IHttpContextAccessor>()?.HttpContext;
        if (http != null)
        {
            http.Response.Headers.ETag = merged.ETag;
            http.Response.Headers.CacheControl = "private, no-cache";

            var ifNoneMatch = http.Request.Headers.IfNoneMatch;
            if (ifNoneMatch.Count > 0 &&
                ifNoneMatch.Any(tag => string.Equals(tag?.Trim(), merged.ETag, StringComparison.Ordinal)))
            {
                http.Response.StatusCode = StatusCodes.Status304NotModified;
                return Ok<IReadOnlyDictionary<string, string>>(merged.Entries);
            }
        }

        return Ok<IReadOnlyDictionary<string, string>>(merged.Entries);
    }
}

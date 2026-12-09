using Microsoft.AspNetCore.Http;

namespace ACLPlugins.Abstractions.Routing
{
    public static class ApiRoutes
    {
        public const string Prefix = "/api";

        /// <summary>按路径段匹配（/api、/api/...）；/apix、/api-docs 是页面。</summary>
        public static bool IsApiRequest(HttpContext context) => context.Request.Path.StartsWithSegments(Prefix);
    }
}

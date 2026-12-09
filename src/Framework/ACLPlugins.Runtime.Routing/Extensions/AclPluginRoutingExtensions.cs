using System;
using System.Collections.Generic;
using System.Reflection;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Runtime.Routing.Middlewares;
using ACLPlugins.Runtime.Routing.Services;
using ACLPlugins.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Routing.Extensions
{
    /// <summary>
    /// 插件路由扫描器
    /// </summary>
    public static class PluginRouteScanner
    {
        public static List<ApiFunctionInfo> ScanAssembly(Assembly assembly, string pluginId = "")
        {
            var results = new List<ApiFunctionInfo>();
            if (assembly == null) return results;

            Type[] types;
            try { types = assembly.GetTypes(); } catch { return results; }

            foreach (var type in types)
            {
                if (type.IsAbstract || !type.IsClass) continue;

                var routeAttr = type.GetCustomAttribute<ApiRouteAttribute>(inherit: true);
                if (routeAttr == null) continue;

                var basePath = routeAttr.BasePath ?? string.Empty;
                var serviceName = !string.IsNullOrEmpty(routeAttr.Name) ? routeAttr.Name : type.Name;

                var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                foreach (var method in methods)
                {
                    var funcAttrs = method.GetCustomAttributes<ApiFunctionAttribute>(inherit: true).ToList();
                    if (funcAttrs.Count == 0) continue;

                    var aiToolAttr = method.GetCustomAttribute<AiToolAttribute>(inherit: true);
                    foreach (var funcAttr in funcAttrs)
                    {
                        var relativeRoute = funcAttr.Route ?? string.Empty;
                        var fullPath = CombinePaths(basePath, relativeRoute);

                        var info = new ApiFunctionInfo
                        {
                            ServiceName = serviceName,
                            MethodName = method.Name,
                            BasePath = basePath,
                            Route = relativeRoute,
                            FullPath = fullPath,
                            HttpMethod = (funcAttr.Method ?? "*").ToUpperInvariant(),
                            Description = funcAttr.Description ?? string.Empty,
                            ServiceType = type,
                            MethodInfo = method,
                            PluginId = pluginId,
                            AllowAnonymous = funcAttr.AllowAnonymous,
                            Permission = ResolvePermission(funcAttr, routeAttr.Permission, pluginId, serviceName, method.Name)
                        };

                        ApplyAiTool(info, aiToolAttr);
                        results.Add(info);
                    }
                }
            }

            return results;
        }

        private static string? ResolvePermission(
            ApiFunctionAttribute funcAttr,
            string? routePermission,
            string pluginId,
            string serviceName,
            string methodName)
        {
            if (funcAttr.AllowAnonymous || !funcAttr.CheckPermission) return null;
            if (!string.IsNullOrWhiteSpace(funcAttr.Permission)) return funcAttr.Permission.Trim();
            if (!string.IsNullOrWhiteSpace(routePermission)) return routePermission.Trim();
            return PermissionCodes.ForStandaloneApi(pluginId, serviceName, methodName);
        }

        /// <summary>
        /// 与 HTTP 路由同一趟方法扫描。匿名或未鉴权接口即使贴了 <see cref="AiToolAttribute"/> 也不暴露给模型。
        /// </summary>
        private static void ApplyAiTool(ApiFunctionInfo info, AiToolAttribute? aiTool)
        {
            if (aiTool == null || string.IsNullOrWhiteSpace(aiTool.Name)) return;
            if (info.AllowAnonymous || string.IsNullOrWhiteSpace(info.Permission)) return;

            info.IsAiTool = true;
            info.AiToolName = aiTool.Name.Trim();
            info.AiToolDescription = string.IsNullOrWhiteSpace(aiTool.Description)
                ? info.Description
                : aiTool.Description.Trim();
            info.AiToolPromptTitle = string.IsNullOrWhiteSpace(aiTool.PromptTitle)
                ? null
                : aiTool.PromptTitle.Trim();
            info.AiToolConfirmBeforeExecute = aiTool.ConfirmBeforeExecute;
        }

        private static string CombinePaths(string basePath, string relativePath)
        {
            basePath = (basePath ?? string.Empty).TrimEnd('/');
            relativePath = (relativePath ?? string.Empty).TrimStart('/');

            if (string.IsNullOrEmpty(basePath) && string.IsNullOrEmpty(relativePath)) return "/";
            if (string.IsNullOrEmpty(basePath)) return "/" + relativePath;
            if (string.IsNullOrEmpty(relativePath)) return basePath;

            return $"{basePath}/{relativePath}";
        }
    }

    /// <summary>
    /// 插件路由注册与中间件挂载扩展
    /// </summary>
    public static class AclPluginRoutingExtensions
    {
        /// <summary>
        /// 注册 ACL 插件自研路由引擎服务
        /// </summary>
        public static IServiceCollection AddAclPluginRouting(this IServiceCollection services)
        {
            services.AddSingleton<IServiceRouter, DefaultServiceRouter>();
            services.AddSingleton<IParameterBinder, DefaultParameterBinder>();
            services.AddSingleton<IServiceInvoker, DefaultServiceInvoker>();
            services.AddSingleton<IServiceExecutor, DefaultServiceExecutor>();
            return services;
        }

        /// <summary>
        /// 启用 ACL 插件 HTTP 路由中间件
        /// </summary>
        public static IApplicationBuilder UseAclPluginRouting(this IApplicationBuilder app)
        {
            return app.UseMiddleware<PluginRoutingMiddleware>();
        }
    }
}

using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace ACLPlugins.Runtime.Routing.Services
{
    /// <summary>
    /// 默认服务路由器实现
    /// </summary>
    public class DefaultServiceRouter : IServiceRouter
    {
        private readonly ILogger<DefaultServiceRouter> _logger;

        // 存储精确 URI 路由：key = (Path, Method), value = ApiFunctionInfo
        private readonly ConcurrentDictionary<(string Path, string Method), ApiFunctionInfo> _uriRoutes = new();

        // 存储 URI 模板正则缓存：key = UriTemplate, value = Regex
        private readonly ConcurrentDictionary<string, Regex> _uriTemplatePatterns = new();

        // 路由结果缓存
        private readonly ConcurrentDictionary<string, ServiceRouteResult> _routeCache = new();

        public DefaultServiceRouter(ILogger<DefaultServiceRouter> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public Task<ServiceRouteResult> RouteAsync(ServiceRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            var uriPath = request.UriPath;
            if (!string.IsNullOrEmpty(uriPath))
            {
                var uriResult = RouteByUri(uriPath, request.HttpMethod);
                if (uriResult.Found)
                {
                    return Task.FromResult(uriResult);
                }
            }

            // 回退到基于 ServiceName 与 MethodName
            if (!string.IsNullOrEmpty(request.ServiceName) && !string.IsNullOrEmpty(request.MethodName))
            {
                // 同一方法可能登记在多个 (Path, Method) 下。字典遍历顺序不固定，
                // 所以先取请求方法完全匹配的，再取通配 "*"，最后按 Path、Method 排序取第一个。
                var method = (request.HttpMethod ?? "*").ToUpperInvariant();
                var candidates = _uriRoutes
                    .Where(kv =>
                        kv.Value.ServiceName.Equals(request.ServiceName, StringComparison.OrdinalIgnoreCase) &&
                        kv.Value.MethodName.Equals(request.MethodName, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(kv => kv.Key.Path, StringComparer.Ordinal)
                    .ThenBy(kv => kv.Key.Method, StringComparer.Ordinal)
                    .ToList();
                var found = candidates.FirstOrDefault(kv => kv.Key.Method == method).Value
                    ?? candidates.FirstOrDefault(kv => kv.Key.Method == "*").Value
                    ?? candidates.FirstOrDefault().Value;

                if (found != null)
                {
                    return Task.FromResult(new ServiceRouteResult
                    {
                        Found = true,
                        Function = found
                    });
                }
            }

            return Task.FromResult(new ServiceRouteResult
            {
                Found = false,
                ErrorMessage = $"未找到匹配的服务路由: {request.HttpMethod} {uriPath ?? $"{request.ServiceName}.{request.MethodName}"}"
            });
        }

        public ServiceRouteResult RouteByUri(string uriPath, string? httpMethod = null)
        {
            if (string.IsNullOrEmpty(uriPath))
            {
                return new ServiceRouteResult { Found = false, ErrorMessage = "URI 路径为空" };
            }

            var normalizedPath = NormalizePath(uriPath);
            var normalizedMethod = (httpMethod ?? "*").ToUpperInvariant();
            var cacheKey = $"{normalizedMethod}:{normalizedPath}";

            if (_routeCache.TryGetValue(cacheKey, out var cachedResult))
            {
                return cachedResult;
            }

            // 1. 精确匹配
            if (_uriRoutes.TryGetValue((normalizedPath, normalizedMethod), out var exactFunction) ||
                _uriRoutes.TryGetValue((normalizedPath, "*"), out exactFunction))
            {
                var result = new ServiceRouteResult
                {
                    Found = true,
                    Function = exactFunction,
                    MatchedTemplate = exactFunction.FullPath
                };
                _routeCache.TryAdd(cacheKey, result);
                return result;
            }

            // 2. URI 模板正则匹配。多条都能配上时，字面路径段多的优先。
            // /api/attachments/file/{id} 必须赢过 /api/attachments/{ownerType}/{ownerId}。
            ApiFunctionInfo? bestFunction = null;
            string? bestTemplate = null;
            var bestScore = -1;
            foreach (var kvp in _uriRoutes)
            {
                var template = kvp.Key.Path;
                var method = kvp.Key.Method;

                if (method != "*" && !string.Equals(method, normalizedMethod, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!MatchUriTemplate(template, normalizedPath))
                    continue;

                var score = TemplateSpecificity(template);
                if (score <= bestScore)
                    continue;
                bestScore = score;
                bestFunction = kvp.Value;
                bestTemplate = template;
            }

            if (bestFunction != null && bestTemplate != null)
            {
                var result = new ServiceRouteResult
                {
                    Found = true,
                    Function = bestFunction,
                    MatchedTemplate = bestTemplate
                };
                _routeCache.TryAdd(cacheKey, result);
                return result;
            }

            var notFound = new ServiceRouteResult
            {
                Found = false,
                ErrorMessage = $"未找到匹配的 URI 路由: {normalizedMethod} {normalizedPath}"
            };
            return notFound;
        }

        public void RegisterService(ApiFunctionInfo function)
        {
            if (function == null) throw new ArgumentNullException(nameof(function));

            var normalizedPath = NormalizePath(function.FullPath);
            var normalizedMethod = (function.HttpMethod ?? "*").ToUpperInvariant();

            _uriRoutes[(normalizedPath, normalizedMethod)] = function;

            // 清空路由缓存以使新路由生效
            _routeCache.Clear();

            _logger.LogInformation("[ServiceRouter] 已注册插件路由: {Method} {Path} -> {Service}.{Action}",
                normalizedMethod, normalizedPath, function.ServiceName, function.MethodName);
        }

        public void UnregisterPluginServices(string pluginId)
        {
            if (string.IsNullOrEmpty(pluginId)) return;

            var toRemove = _uriRoutes.Where(r => r.Value.PluginId.Equals(pluginId, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var item in toRemove)
            {
                _uriRoutes.TryRemove(item.Key, out _);
            }

            _routeCache.Clear();
            _logger.LogInformation("[ServiceRouter] 已注销插件 {PluginId} 的 {Count} 个路由端点", pluginId, toRemove.Count);
        }

        public IReadOnlyCollection<ApiFunctionInfo> GetAllRoutes()
        {
            // 与路由表同一份数据：key 为 (路径, 方法)，同路径不同 HTTP 方法各占一条。
            return _uriRoutes.Values.ToList().AsReadOnly();
        }

        private string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "/";
            var pathOnly = path.Split('?')[0];
            if (!pathOnly.StartsWith("/")) pathOnly = "/" + pathOnly;
            if (pathOnly.Length > 1 && pathOnly.EndsWith("/")) pathOnly = pathOnly.TrimEnd('/');
            return pathOnly.ToLowerInvariant();
        }

        private static int TemplateSpecificity(string template)
        {
            var score = 0;
            foreach (var segment in template.Split('/', StringSplitOptions.RemoveEmptyEntries))
                score += segment.StartsWith('{') ? 1 : 8;
            return score;
        }

        private bool MatchUriTemplate(string template, string path)
        {
            if (string.IsNullOrEmpty(template) || !template.Contains("{")) return false;

            var pattern = _uriTemplatePatterns.GetOrAdd(template, t =>
            {
                var regexPattern = "^" + Regex.Escape(t)
                    .Replace("\\{", "{")
                    .Replace("\\}", "}")
                    .Replace("{", "(?<")
                    .Replace("}", ">[^/]+)") + "$";

                return new Regex(regexPattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
            });

            return pattern.IsMatch(path);
        }
    }
}

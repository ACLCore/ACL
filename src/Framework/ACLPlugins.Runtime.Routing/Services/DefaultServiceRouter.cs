using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace ACLPlugins.Runtime.Routing.Services
{
    /// <summary>
    /// 插件服务路由表。固定路径和带 {参数} 的路径分开放，只给固定路径做结果缓存，避免动态 ID 把缓存撑满。
    /// </summary>
    public class DefaultServiceRouter : IServiceRouter
    {
        private static readonly IReadOnlyDictionary<string, string> EmptyPathParameters =
            ReadOnlyDictionary<string, string>.Empty;

        private readonly ILogger<DefaultServiceRouter> _logger;
        private readonly ConcurrentDictionary<(string Path, string Method), ApiFunctionInfo> _staticRoutes = new();
        private readonly ConcurrentDictionary<(string Path, string Method), ApiFunctionInfo> _templateRoutes = new();
        private readonly RouteTemplateMatcher _templateMatcher = new();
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
                var method = (request.HttpMethod ?? "*").ToUpperInvariant();
                var candidates = EnumerateAllEntries()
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
                        Function = found,
                        PathParameters = EmptyPathParameters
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

            var preservedPath = RouteTemplateMatcher.TrimPathPreserveCase(uriPath);
            var normalizedPath = preservedPath.ToLowerInvariant();
            var normalizedMethod = (httpMethod ?? "*").ToUpperInvariant();
            var cacheKey = $"{normalizedMethod}:{normalizedPath}";

            if (_routeCache.TryGetValue(cacheKey, out var cachedResult))
            {
                return cachedResult;
            }

            // 1. 静态精确路由匹配（表内不含任何 {param} 模板键）
            if (_staticRoutes.TryGetValue((normalizedPath, normalizedMethod), out var exactFunction) ||
                _staticRoutes.TryGetValue((normalizedPath, "*"), out exactFunction))
            {
                var result = new ServiceRouteResult
                {
                    Found = true,
                    Function = exactFunction,
                    MatchedTemplate = exactFunction.FullPath,
                    PathParameters = EmptyPathParameters
                };
                _routeCache.TryAdd(cacheKey, result);
                return result;
            }

            // 2. 动态模板路由匹配：字面段权重更高者优先；同权重下精确 HTTP 方法优先于通配 "*"
            ApiFunctionInfo? bestFunction = null;
            string? bestTemplate = null;
            Match? bestMatch = null;
            string[]? bestParamNames = null;
            var bestRank = -1;

            foreach (var kvp in _templateRoutes)
            {
                var template = kvp.Key.Path;
                var method = kvp.Key.Method;
                var isWildcard = method == "*";

                if (!isWildcard && !string.Equals(method, normalizedMethod, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!_templateMatcher.TryMatch(template, preservedPath, out var match, out var paramNames, out var specificity))
                    continue;

                var rank = (specificity * 2) + (isWildcard ? 0 : 1);
                if (rank <= bestRank)
                    continue;

                bestRank = rank;
                bestFunction = kvp.Value;
                bestTemplate = template;
                bestMatch = match;
                bestParamNames = paramNames;
            }

            if (bestFunction != null && bestTemplate != null && bestMatch != null && bestParamNames != null)
            {
                return new ServiceRouteResult
                {
                    Found = true,
                    Function = bestFunction,
                    MatchedTemplate = bestTemplate,
                    PathParameters = _templateMatcher.ExtractParameters(bestMatch, bestParamNames)
                };
            }

            return new ServiceRouteResult
            {
                Found = false,
                ErrorMessage = $"未找到匹配的 URI 路由: {normalizedMethod} {normalizedPath}"
            };
        }

        public void RegisterService(ApiFunctionInfo function)
        {
            if (function == null) throw new ArgumentNullException(nameof(function));

            var normalizedPath = NormalizePath(function.FullPath);
            var normalizedMethod = (function.HttpMethod ?? "*").ToUpperInvariant();
            var targetTable = RouteTemplateMatcher.IsTemplate(normalizedPath) ? _templateRoutes : _staticRoutes;
            targetTable[(normalizedPath, normalizedMethod)] = function;

            _routeCache.Clear();

            _logger.LogInformation("[ServiceRouter] 已注册插件路由: {Method} {Path} -> {Service}.{Action}",
                normalizedMethod, normalizedPath, function.ServiceName, function.MethodName);
        }

        public void UnregisterPluginServices(string pluginId)
        {
            if (string.IsNullOrEmpty(pluginId)) return;

            var removed = RemovePluginEntries(_staticRoutes, pluginId)
                        + RemovePluginEntries(_templateRoutes, pluginId, removeCompiledTemplate: true);

            _routeCache.Clear();
            _logger.LogInformation("[ServiceRouter] 已注销插件 {PluginId} 的 {Count} 个路由端点", pluginId, removed);
        }

        public IReadOnlyCollection<ApiFunctionInfo> GetAllRoutes()
        {
            return EnumerateAllEntries().Select(kv => kv.Value).ToList().AsReadOnly();
        }

        private IEnumerable<KeyValuePair<(string Path, string Method), ApiFunctionInfo>> EnumerateAllEntries()
            => _staticRoutes.Concat(_templateRoutes);

        private int RemovePluginEntries(
            ConcurrentDictionary<(string Path, string Method), ApiFunctionInfo> table,
            string pluginId,
            bool removeCompiledTemplate = false)
        {
            var toRemove = table.Where(r => r.Value.PluginId.Equals(pluginId, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var item in toRemove)
            {
                table.TryRemove(item.Key, out _);
                if (removeCompiledTemplate && !table.Keys.Any(k => k.Path == item.Key.Path))
                {
                    _templateMatcher.Remove(item.Key.Path);
                }
            }
            return toRemove.Count;
        }

        private static string NormalizePath(string path)
            => RouteTemplateMatcher.TrimPathPreserveCase(path).ToLowerInvariant();
    }
}

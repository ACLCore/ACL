using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Runtime.Routing.Middlewares
{
    /// <summary>
    /// 插件 HTTP 路由分发与性能监控中间件
    /// </summary>
    public class PluginRoutingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<PluginRoutingMiddleware> _logger;
        private readonly IServiceRouter _serviceRouter;
        private readonly IServiceExecutor _serviceExecutor;
        private readonly long _slowRequestThresholdMs;

        private static readonly JsonSerializerOptions _jsonOptions = AclJsonDefaults.Options;

        public PluginRoutingMiddleware(
            RequestDelegate next,
            ILogger<PluginRoutingMiddleware> logger,
            IServiceRouter serviceRouter,
            IServiceExecutor serviceExecutor,
            IConfiguration? configuration = null)
        {
            _next = next ?? throw new ArgumentNullException(nameof(next));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _serviceRouter = serviceRouter ?? throw new ArgumentNullException(nameof(serviceRouter));
            _serviceExecutor = serviceExecutor ?? throw new ArgumentNullException(nameof(serviceExecutor));
            _slowRequestThresholdMs = configuration?.GetValue<long>("ApiSetting:SlowRequestThresholdMs", 3000) ?? 3000;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var path = context.Request.Path.Value ?? string.Empty;
            var rawPath = ResolveRawRequestPath(context, path);

            // 1. 传入原始路径匹配插件路由，由路由器统一解码路径参数。
            // 请求容器里的 IServiceRouter 是请求所钉那代 Shell 的路由表（见 ShellMiddleware），
            // 与后面解析端点用的容器同代；没有 Shell 时退回 Host 的表。
            var router = context.RequestServices?.GetService<IServiceRouter>() ?? _serviceRouter;
            var routeResult = router.RouteByUri(rawPath, context.Request.Method);
            if (!routeResult.Found)
            {
                // 未命中插件路由，放行给后续管道（如 Blazor、静态文件）
                await _next(context);
                return;
            }

            var stopwatch = Stopwatch.StartNew();

            // 2. 先鉴权（登录 → 权限码），被拒的请求不读请求体：
            //    未登录 / 无权限的调用方不能让服务器缓冲任意大的 body。
            if (routeResult.Function != null && !routeResult.Function.AllowAnonymous
                && context.User?.Identity?.IsAuthenticated != true)
            {
                await ApiErrorWriter.WriteAsync(context, ClientErrorMappers.Required(context.RequestServices), "未登录或会话已失效", KnownErrorCodes.Unauthenticated, _jsonOptions);
                return;
            }

            if (routeResult.Function != null
                && !routeResult.Function.AllowAnonymous
                && !string.IsNullOrWhiteSpace(routeResult.Function.Permission))
            {
                var currentUser = context.RequestServices.GetService<ICurrentUserService>();
                var allowed = currentUser != null && await currentUser.HasPermissionAsync(routeResult.Function.Permission);
                if (!allowed)
                {
                    // 不把缺的权限码回给调用方（只进日志）
                    _logger.LogInformation("[PluginRouting] 拒绝 {Path}：缺少权限 {Permission}", context.Request.Path, routeResult.Function.Permission);
                    await ApiErrorWriter.WriteAsync(context, ClientErrorMappers.Required(context.RequestServices), ForbiddenException.NoPermissionMessage, KnownErrorCodes.Forbidden, _jsonOptions);
                    return;
                }
            }

            // 3. 提取 QueryString 参数
            var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            if (context.Request.Query != null)
            {
                foreach (var query in context.Request.Query)
                {
                    parameters[query.Key] = query.Value.ToString();
                }
            }

            // 4. 只在有 JSON 请求体时读取字符串，不缓冲文件上传或空请求
            string? rawJsonBody = null;
            if (ShouldReadJsonBody(context.Request))
            {
                context.Request.EnableBuffering();
                using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
                rawJsonBody = await reader.ReadToEndAsync();
                context.Request.Body.Position = 0;
            }

            // 5. 构建服务请求
            var request = new ServiceRequest
            {
                UriPath = rawPath,
                HttpMethod = context.Request.Method,
                RequestId = context.TraceIdentifier,
                Parameters = parameters,
                Route = routeResult
            };

            // 6. 执行插件端点逻辑
            var response = await _serviceExecutor.ExecuteAsync(request, context.RequestServices, rawJsonBody);
            stopwatch.Stop();
            var elapsedMs = stopwatch.ElapsedMilliseconds;

            // 针对端点已直接写入二进制流/文件下载或设置 304 NotModified 的场景，记录日志后直接返回，避免写入 JSON Body
            if (context.Response.HasStarted || context.Response.StatusCode == StatusCodes.Status304NotModified)
            {
                if (response.IsSuccess)
                {
                    _logger.LogInformation("[HTTP API (流式响应)] {Method} {Path} -> 耗时: {ElapsedMs}ms, 状态: 成功",
                        context.Request.Method, path, elapsedMs);
                }
                else
                {
                    _logger.LogError("[HTTP API (流式响应业务失败)] {Method} {Path} -> 耗时: {ElapsedMs}ms, 错误码: {ErrorCode}, 原因: {ErrorMessage}",
                        context.Request.Method, path, elapsedMs, response.ErrorCode, response.ErrorMessage);
                }
                return;
            }

            // 7. 写入 HTTP 响应头（工业标准 Header，不污染业务 JSON）
            context.Response.ContentType = "application/json; charset=utf-8";
            // 所有失败体都带当前请求的追踪号（出口不自己填）
            if (!response.IsSuccess && response.Error != null)
                response.Error.TraceId ??= AclTrace.CurrentId;
            AclTrace.Stamp(response.Payload);
            // 状态由映射器按码表给出（只对异常映射出的失败）；端点自己返回的结果仍为 200
            context.Response.StatusCode = response.Error?.HttpStatus ?? StatusCodes.Status200OK;
            context.Response.Headers[AclHttpHeaders.ServerTiming] = $"total;dur={elapsedMs}";
            context.Response.Headers[AclHttpHeaders.ResponseTimeMs] = elapsedMs.ToString();

            // 8. 结构化日志记录与慢请求告警（阈值从配置文件读取，默认 3000ms）
            // 日志里的身份信息不信请求头（客户端可以随便填）：
            // IP 取连接地址——经代理时由宿主的 UseForwardedHeaders 只按受信代理（KnownProxies/KnownNetworks）改写；
            // 用户、组织只取已认证的 claims。
            var clientIp = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var principal = context.User?.Identity?.IsAuthenticated == true ? context.User : null;
            var userName = principal?.Identity?.Name;
            var orgId = principal?.FindFirst(JwtAuthDefaults.OrgIdClaim)?.Value;

            if (elapsedMs >= _slowRequestThresholdMs)
            {
                _logger.LogWarning(@"[HTTP API 慢请求预警] 接口执行耗时超过阈值({ThresholdMs}ms)！
  📌 请求方式/路径:  {Method} {Path}{QueryString}
  ⏱️ 实际耗时:      {ElapsedMs} ms
  👤 用户信息:      {UserName}
  🌐 客户端 IP:     {ClientIp}
  🏭 工厂/组织:     {OrgId}
  📦 返回状态:      {StatusCode} (IsSuccess: {IsSuccess})",
                    _slowRequestThresholdMs,
                    context.Request.Method, path, context.Request.QueryString.Value,
                    elapsedMs,
                    string.IsNullOrEmpty(userName) ? "anonymous" : userName,
                    clientIp,
                    string.IsNullOrEmpty(orgId) ? "N/A" : orgId,
                    context.Response.StatusCode,
                    response.IsSuccess);
            }
            else if (response.IsSuccess)
            {
                _logger.LogInformation("[HTTP API] {Method} {Path} -> 耗时: {ElapsedMs}ms, 状态: 成功",
                    context.Request.Method, path, elapsedMs);
            }
            else
            {
                _logger.LogError("[HTTP API 业务失败] {Method} {Path} -> 耗时: {ElapsedMs}ms, 错误码: {ErrorCode}, 原因: {ErrorMessage}",
                    context.Request.Method, path, elapsedMs, response.ErrorCode, response.ErrorMessage);
            }

            var responseType = response.GetType();
            var responseJsonOptions = context.RequestServices?.GetService<AclJsonDefaults.ShellJsonOptions>()?.Options
                ?? AclJsonDefaults.OptionsFor(response.Payload?.GetType() ?? routeResult.Function?.ServiceType ?? responseType);
            await JsonSerializer.SerializeAsync(context.Response.Body, response, responseType, responseJsonOptions);
        }

        private static string ResolveRawRequestPath(HttpContext context, string fallbackPath)
        {
            var rawTarget = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
            if (string.IsNullOrWhiteSpace(rawTarget) || !rawTarget.StartsWith('/'))
                return fallbackPath;

            var queryIdx = rawTarget.IndexOf('?');
            var rawPath = queryIdx >= 0 ? rawTarget[..queryIdx] : rawTarget;
            if (string.IsNullOrEmpty(rawPath))
                return fallbackPath;

            var pathBase = context.Request.PathBase.Value;
            if (!string.IsNullOrEmpty(pathBase) && rawPath.StartsWith(pathBase, StringComparison.OrdinalIgnoreCase))
            {
                var stripped = rawPath[pathBase.Length..];
                return string.IsNullOrEmpty(stripped) ? "/" : stripped;
            }

            return rawPath;
        }

        private static bool ShouldReadJsonBody(HttpRequest request)
        {
            if (!IsJsonContentType(request.ContentType)) return false;
            if (request.ContentLength > 0) return true;
            if (request.ContentLength == 0) return false;

            // ContentLength 为 null 时（如分块传输），仅对允许带请求体的 HTTP 方法读取
            return !HttpMethods.IsGet(request.Method)
                && !HttpMethods.IsHead(request.Method)
                && !HttpMethods.IsOptions(request.Method);
        }

        private static bool IsJsonContentType(string? contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType)) return false;
            var span = contentType.AsSpan();
            var semicolon = span.IndexOf(';');
            if (semicolon >= 0) span = span[..semicolon];
            span = span.Trim();
            return span.Equals("application/json", StringComparison.OrdinalIgnoreCase)
                || (span.StartsWith("application/", StringComparison.OrdinalIgnoreCase)
                    && span.EndsWith("+json", StringComparison.OrdinalIgnoreCase));
        }
    }
}

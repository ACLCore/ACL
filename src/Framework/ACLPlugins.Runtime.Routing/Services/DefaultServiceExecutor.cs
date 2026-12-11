using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace ACLPlugins.Runtime.Routing.Services
{
    /// <summary>
    /// 默认服务执行器实现（执行路由匹配、参数绑定与服务调用）
    /// </summary>
    public class DefaultServiceExecutor : IServiceExecutor
    {
        private readonly IServiceRouter _serviceRouter;
        private readonly IParameterBinder _parameterBinder;
        private readonly IServiceInvoker _serviceInvoker;
        private readonly ILogger<DefaultServiceExecutor> _logger;
        private readonly IClientErrorMapper _errorMapper;
        private readonly RouteTemplateMatcher _fallbackTemplateMatcher = new();

        public DefaultServiceExecutor(
            IServiceRouter serviceRouter,
            IParameterBinder parameterBinder,
            IServiceInvoker serviceInvoker,
            ILogger<DefaultServiceExecutor> logger,
            IClientErrorMapper errorMapper)
        {
            _errorMapper = errorMapper ?? throw new ArgumentNullException(nameof(errorMapper));
            _serviceRouter = serviceRouter ?? throw new ArgumentNullException(nameof(serviceRouter));
            _parameterBinder = parameterBinder ?? throw new ArgumentNullException(nameof(parameterBinder));
            _serviceInvoker = serviceInvoker ?? throw new ArgumentNullException(nameof(serviceInvoker));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<ApiResponse> ExecuteAsync(
            ServiceRequest request,
            IServiceProvider serviceProvider,
            string? rawJsonBody = null)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            using var trace = AclTrace.StartOperationIfNone("ACL.ServiceExecute");

            try
            {
                // 1. 路由匹配：入口已匹配的直接用，否则查执行器自己的表
                var routeResult = request.Route is { Found: true, Function: not null }
                    ? request.Route
                    : await _serviceRouter.RouteAsync(request);
                if (!routeResult.Found || routeResult.Function == null)
                {
                    return ApiResponse.Failure(
                        routeResult.ErrorMessage ?? $"未找到匹配的服务端点: {request.HttpMethod} {request.UriPath}",
                        errorCode: KnownErrorCodes.ServiceNotFound);
                }

                var function = routeResult.Function;

                // 2. 复用路由匹配时已提取的路径参数
                var requestParams = request.Parameters ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                if (routeResult.PathParameters != null)
                {
                    foreach (var kvp in routeResult.PathParameters)
                    {
                        requestParams[kvp.Key] = kvp.Value;
                    }
                }
                else if (!string.IsNullOrEmpty(routeResult.MatchedTemplate) && !string.IsNullOrEmpty(request.UriPath))
                {
                    foreach (var kvp in _fallbackTemplateMatcher.ExtractParameters(routeResult.MatchedTemplate, request.UriPath))
                    {
                        requestParams[kvp.Key] = kvp.Value;
                    }
                }

                // 3. 参数绑定
                var bindResult = await _parameterBinder.BindParametersAsync(function, requestParams, rawJsonBody);
                if (!bindResult.Success)
                {
                    // 真正的绑定/解析失败：400 INVALID_REQUEST（状态按码表）
                    var message = string.Join("; ", bindResult.Errors.ConvertAll(e => e.ErrorMessage));
                    return _errorMapper.Failure(message, KnownErrorCodes.InvalidRequest);
                }

                // 4. 服务调用
                var invocationResult = await _serviceInvoker.InvokeAsync(function, bindResult.BoundParameters, serviceProvider);

                // 5. 组装响应
                if (invocationResult is ApiResponse apiResp)
                {
                    return apiResp;
                }

                var returnType = function.MethodInfo.ReturnType;
                if (invocationResult == null &&
                    (returnType == typeof(void) || returnType == typeof(Task) || returnType == typeof(ValueTask)))
                {
                    return ApiResponse.Success();
                }

                // 如果返回的是普通对象或基本类型，自动包装为 ApiResponse<T>
                var responseType = typeof(ApiResponse<>).MakeGenericType(invocationResult?.GetType() ?? typeof(object));
                var wrapped = (ApiResponse)Activator.CreateInstance(responseType, invocationResult)!;
                return wrapped;
            }
            catch (Exception ex)
            {
                return _errorMapper.Map(ex,
                    new ClientErrorContext("ServiceExecutor", $"{request.HttpMethod} {request.UriPath}"),
                    _logger);
            }
        }
    }
}

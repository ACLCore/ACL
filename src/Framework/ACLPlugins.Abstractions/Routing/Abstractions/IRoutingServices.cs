using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions.Routing
{
    /// <summary>
    /// 服务路由器接口
    /// </summary>
    public interface IServiceRouter
    {
        Task<ServiceRouteResult> RouteAsync(ServiceRequest request);
        ServiceRouteResult RouteByUri(string uriPath, string? httpMethod = null);
        void RegisterService(ApiFunctionInfo function);
        void UnregisterPluginServices(string pluginId);
        IReadOnlyCollection<ApiFunctionInfo> GetAllRoutes();
    }

    /// <summary>
    /// 参数绑定器接口
    /// </summary>
    public interface IParameterBinder
    {
        Task<ParameterBindingResult> BindParametersAsync(
            ApiFunctionInfo function,
            IDictionary<string, object?> requestParameters,
            string? rawJsonBody = null);
    }

    /// <summary>
    /// 服务调用器接口
    /// </summary>
    public interface IServiceInvoker
    {
        Task<object?> InvokeAsync(
            ApiFunctionInfo function,
            object?[] parameters,
            IServiceProvider serviceProvider);
    }

    /// <summary>
    /// 服务执行中枢接口
    /// </summary>
    public interface IServiceExecutor
    {
        Task<ApiResponse> ExecuteAsync(ServiceRequest request, IServiceProvider serviceProvider, string? rawJsonBody = null);
    }
}

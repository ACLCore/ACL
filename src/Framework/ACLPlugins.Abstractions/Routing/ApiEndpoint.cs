using System;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ACLPlugins.Abstractions.Routing
{
    /// <summary>
    /// 插件 HTTP 接入端点基类（类似 Controller，专门用于接收外部请求并调用具体服务）
    /// 为继承类提供开箱即用的用户身份、容器上下文、日志记录以及快捷响应构造器。
    /// </summary>
    public abstract class ApiEndpoint
    {
        private ILogger? _logger;

        /// <summary>
        /// 当前端点的日志记录器（自动绑定派生类的类型分类，开箱即用）
        /// </summary>
        public ILogger Logger => _logger ??= ServiceProvider?.GetService<ILoggerFactory>()?.CreateLogger(GetType()) 
                                             ?? NullLogger.Instance;

        /// <summary>
        /// 当前请求的作用域服务容器
        /// </summary>
        public IServiceProvider ServiceProvider { get; private set; } = default!;

        /// <summary>
        /// 当前 HTTP 请求的上下文（未处于 HTTP 请求流中时可能为 null）
        /// </summary>
        public HttpContext? HttpContext => ServiceProvider?.GetService<IHttpContextAccessor>()?.HttpContext;

        /// <summary>
        /// 当前登录用户的 ClaimsPrincipal 身份对象
        /// </summary>
        public ClaimsPrincipal? User => HttpContext?.User;

        /// <summary>
        /// 当前登录用户唯一标识 (UserId / Subject)
        /// </summary>
        public string? UserId => User?.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                                 ?? User?.FindFirst("sub")?.Value 
                                 ?? User?.FindFirst("uid")?.Value;

        /// <summary>
        /// 当前登录用户名
        /// </summary>
        public string? UserName => User?.Identity?.Name 
                                   ?? User?.FindFirst(ClaimTypes.Name)?.Value 
                                   ?? User?.FindFirst("name")?.Value;

        /// <summary>
        /// 当前租户 ID（多租户场景）
        /// </summary>
        public string? TenantId => User?.FindFirst("tenant_id")?.Value 
                                   ?? User?.FindFirst("tenantid")?.Value;

        /// <summary>
        /// 当前请求是否通过身份验证
        /// </summary>
        public bool IsAuthenticated => User?.Identity?.IsAuthenticated ?? false;

        /// <summary>
        /// 从当前请求容器中解析指定服务（必须存在，否则抛出异常）
        /// </summary>
        public TService GetService<TService>() where TService : notnull
        {
            if (ServiceProvider == null)
                throw new InvalidOperationException("PluginEndpoint 尚未初始化 ServiceProvider 上下文。");

            return ServiceProvider.GetRequiredService<TService>();
        }

        /// <summary>
        /// 尝试从当前请求容器中解析指定服务（不存在时返回 null）
        /// </summary>
        public TService? FindService<TService>() where TService : class
        {
            return ServiceProvider?.GetService<TService>();
        }

        /// <summary>
        /// 构造成功响应（无数据）
        /// </summary>
        protected ApiResponse Ok() => ApiResponse.Success();

        /// <summary>
        /// 构造成功响应（带数据）
        /// </summary>
        protected ApiResponse<T> Ok<T>(T data) => ApiResponse<T>.Success(data);

        /// <summary>
        /// 构造失败响应
        /// </summary>
        protected ApiResponse Fail(string errorMessage, string? errorCode = null, Exception? exception = null) 
            => ApiResponse.Failure(ACLPlugins.Abstractions.Localization.UiText.T(GetType().Assembly, errorMessage), errorCode, exception);

        /// <summary>
        /// 构造泛型失败响应
        /// </summary>
        protected ApiResponse<T> Fail<T>(string errorMessage, string? errorCode = null, Exception? exception = null) 
            => ApiResponse<T>.Failure(ACLPlugins.Abstractions.Localization.UiText.T(GetType().Assembly, errorMessage), errorCode, exception);

        /// <summary>
        /// 快捷输出 Information 级别日志
        /// </summary>
        protected void LogInfo(string message, params object?[] args) => Logger.LogInformation(message, args);

        /// <summary>
        /// 快捷输出 Warning 级别日志
        /// </summary>
        protected void LogWarning(string message, params object?[] args) => Logger.LogWarning(message, args);

        /// <summary>
        /// 快捷输出 Error 级别日志
        /// </summary>
        protected void LogError(string message, params object?[] args) => Logger.LogError(message, args);

        /// <summary>
        /// 快捷输出包含异常堆栈的 Error 级别日志
        /// </summary>
        protected void LogError(Exception? exception, string message, params object?[] args) => Logger.LogError(exception, message, args);

        /// <summary>
        /// 框架内部在执行 Action 前自动注入请求上下文
        /// </summary>
        public void AttachContext(IServiceProvider serviceProvider)
        {
            ServiceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }
    }
}

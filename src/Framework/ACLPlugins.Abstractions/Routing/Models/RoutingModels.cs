using System;
using System.Collections.Generic;
using System.Reflection;

namespace ACLPlugins.Abstractions.Routing
{
    /// <summary>
    /// API 方法元数据信息
    /// </summary>
    public class ApiFunctionInfo
    {
        public string ServiceName { get; set; } = string.Empty;
        public string MethodName { get; set; } = string.Empty;
        public string? BasePath { get; set; }
        public string? Route { get; set; }
        public string FullPath { get; set; } = string.Empty;
        public string HttpMethod { get; set; } = "*";
        public string Description { get; set; } = string.Empty;
        public Type ServiceType { get; set; } = null!;
        public MethodInfo MethodInfo { get; set; } = null!;
        public string PluginId { get; set; } = string.Empty;
        public bool AllowAnonymous { get; set; }

        /// <summary>
        /// 调用本接口所需的权限编码。匿名接口为空；其余未声明时由扫描器按模块/端点/方法生成。
        /// </summary>
        public string? Permission { get; set; }

        /// <summary>扫描时读到 <c>[AiTool]</c> 且通过鉴权门槛后为 true。对话只消费内存目录，不再扫程序集。</summary>
        public bool IsAiTool { get; set; }

        public string? AiToolName { get; set; }

        public string? AiToolDescription { get; set; }

        public string? AiToolPromptTitle { get; set; }

        public bool AiToolConfirmBeforeExecute { get; set; }
    }

    /// <summary>
    /// 服务请求抽象
    /// </summary>
    public class ServiceRequest
    {
        public string? UriPath { get; set; }
        public string? HttpMethod { get; set; }
        public string? ServiceName { get; set; }
        public string? MethodName { get; set; }
        public string? RequestId { get; set; }
        public IDictionary<string, object?> Parameters { get; set; } = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 入口已经匹配到的路由。带上它，执行器不再二次查表，请求全程用同一条路由。
        /// </summary>
        public ServiceRouteResult? Route { get; set; }
    }

    /// <summary>
    /// 服务路由匹配结果
    /// </summary>
    public class ServiceRouteResult
    {
        public bool Found { get; set; }
        public ApiFunctionInfo? Function { get; set; }
        public string? MatchedTemplate { get; set; }
        public IReadOnlyDictionary<string, string>? PathParameters { get; set; }
        public string? ErrorMessage { get; set; }
    }

    /// <summary>
    /// 参数绑定错误
    /// </summary>
    public class ParameterBindingError
    {
        public string ParameterName { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
    }

    /// <summary>
    /// 参数绑定结果
    /// </summary>
    public class ParameterBindingResult
    {
        public bool Success { get; set; }
        public object?[] BoundParameters { get; set; } = Array.Empty<object?>();
        public List<ParameterBindingError> Errors { get; set; } = new();

        public static ParameterBindingResult Succeeded(object?[] boundParameters)
            => new ParameterBindingResult { Success = true, BoundParameters = boundParameters };

        public static ParameterBindingResult Failed(string errorMessage, string parameterName = "")
        {
            var res = new ParameterBindingResult { Success = false };
            res.Errors.Add(new ParameterBindingError { ParameterName = parameterName, ErrorMessage = errorMessage });
            return res;
        }
    }
}

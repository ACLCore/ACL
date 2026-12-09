using System;
using System.Reflection;
using System.Text.Json.Serialization;
using ACLPlugins.Abstractions.Localization;

namespace ACLPlugins.Abstractions.Routing
{
    /// <summary>
    /// 错误信息对象（用于包装错误详情）
    /// </summary>
    public class ApiResponseError
    {
        [JsonPropertyName("title")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Title { get; set; }

        [JsonPropertyName("code")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Code { get; set; }

        [JsonPropertyName("message")]
        public string Message { get; set; } = string.Empty;

        [JsonPropertyName("exception")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Exception { get; set; }

        /// <summary>追踪号：与服务端错误日志里的 traceId 相同，用于排查（不含任何异常原文）。</summary>
        [JsonPropertyName("traceId")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? TraceId { get; set; }

        /// <summary>映射器按码表给出的 HTTP 状态（只在服务端用，不进 JSON）；为空时宿主写 200。</summary>
        [JsonIgnore]
        public int? HttpStatus { get; set; }

        [JsonPropertyName("timestamp")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? Timestamp { get; set; }
    }

    /// <summary>
    /// 非泛型统一响应
    /// </summary>
    public class ApiResponse
    {
        /// <summary>非泛型视角下的数据（边界填追踪号用），不序列化。</summary>
        [JsonIgnore]
        public virtual object? Payload => null;

        [JsonPropertyName("isSuccess")]
        public bool IsSuccess { get; set; }

        [JsonPropertyName("error")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ApiResponseError? Error { get; set; }

        [JsonIgnore]
        public string ErrorMessage => Error?.Message ?? string.Empty;

        [JsonIgnore]
        public string? ErrorCode => Error?.Code;

        public ApiResponse() { }

        public ApiResponse(bool isSuccess, string errorMessage = "", string? errorCode = null, Exception? exception = null, string? title = null)
        {
            IsSuccess = isSuccess;
            if (!isSuccess || !string.IsNullOrEmpty(errorMessage) || exception != null)
            {
                Error = new ApiResponseError
                {
                    Title = title,
                    Code = errorCode,
                    Message = errorMessage,
                    Exception = exception?.Message,
                    Timestamp = DateTime.UtcNow
                };
            }
        }

        public static ApiResponse Success() => new ApiResponse(true);

        public static ApiResponse Failure(string errorMessage, string? errorCode = null, Exception? exception = null, string? title = null)
            => new ApiResponse(false, errorMessage, errorCode, exception, title);

        /// <summary>
        /// 按模板与当前请求界面语言构造失败响应（遵循 0005：中文模板作为 PO msgid，参数不插值到原文中）。
        /// </summary>
        public static ApiResponse FailureLocalized(Assembly? owner, string messageTemplate, string? errorCode = null, params object?[] args)
            => new ApiResponse(false, UiText.T(owner, messageTemplate, args), errorCode);
    }

    /// <summary>
    /// 泛型统一响应包装
    /// </summary>
    public class ApiResponse<T> : ApiResponse
    {
        [JsonPropertyName("data")]
        public T? Data { get; set; }

        [JsonIgnore]
        public override object? Payload => Data;

        public ApiResponse() { }

        public ApiResponse(T? data) : base(true)
        {
            Data = data;
        }

        public ApiResponse(bool isSuccess, T? data = default, string errorMessage = "", string? errorCode = null, Exception? exception = null, string? title = null)
            : base(isSuccess, errorMessage, errorCode, exception, title)
        {
            Data = data;
        }

        public static ApiResponse<T> Success(T? data) => new ApiResponse<T>(data);

        public static new ApiResponse<T> Failure(string errorMessage, string? errorCode = null, Exception? exception = null, string? title = null)
            => new ApiResponse<T>(false, default, errorMessage, errorCode, exception, title);

        /// <summary>
        /// 按模板与当前请求界面语言构造泛型失败响应（遵循 0005：中文模板作为 PO msgid，参数不插值到原文中）。
        /// </summary>
        public static new ApiResponse<T> FailureLocalized(Assembly? owner, string messageTemplate, string? errorCode = null, params object?[] args)
            => new ApiResponse<T>(false, default, UiText.T(owner, messageTemplate, args), errorCode);
    }
}

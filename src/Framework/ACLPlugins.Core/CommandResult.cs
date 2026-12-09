using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Commands;

/// <summary>
/// 后端命令执行结果指令包装，用于直接指示前端 UI 行为（跳转、Toast、刷新等）
/// </summary>
public class CommandResult : ACLPlugins.Abstractions.Routing.ITraceIdCarrier
{
    public bool SuccessStatus { get; set; } = true;
    public string Action { get; set; } = "None"; // "Navigate", "Toast", "Refresh"
    public string? Url { get; set; }
    public string? Message { get; set; }
    public string Severity { get; set; } = "success"; // "success", "error", "warning", "info"
    public bool RefreshTable { get; set; }
    public object? Data { get; set; }

    /// <summary>失败或部分失败时的追踪号（与错误日志一致），只由 CommandDispatcher 经 AclTrace.Stamp 填写。</summary>
    public string? TraceId { get; set; }

    /// <summary>整体成功但有被拒项（批量追加）：也要追踪号。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool PartialFailure { get; set; }

    bool ACLPlugins.Abstractions.Routing.ITraceIdCarrier.NeedsTraceId => !SuccessStatus || PartialFailure;

    public static CommandResult Ok(object? data = null)
    {
        if (data is CommandResult existingResult)
            return existingResult;

        return new CommandResult { SuccessStatus = true, Data = data };
    }

    /// <summary>失败时的码（与 ApiResponse.error.code 同一张码表）。处理器自己给的失败提示是业务校验：INVALID_REQUEST。</summary>
    public string? Code { get; set; }

    public static CommandResult Fail(string message, string code = ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest) => new()
    {
        SuccessStatus = false,
        Action = "Toast",
        Message = message,
        Severity = "error",
        Code = code
    };

    /// <summary>经 <see cref="ACLPlugins.Abstractions.Routing.IClientErrorMapper"/> 清洗后的失败结果。</summary>
    public static CommandResult FailMapped(ACLPlugins.Abstractions.Routing.IClientErrorMapper mapper, Exception ex, string exit, Microsoft.Extensions.Logging.ILogger logger)
    {
        var api = mapper.Map(ex, new ACLPlugins.Abstractions.Routing.ClientErrorContext(exit, null), logger);
        return Fail(api.Error?.Message ?? "服务器处理请求时出错。", api.Error?.Code ?? ACLPlugins.Abstractions.Routing.KnownErrorCodes.InternalServerError);
    }

    public static CommandResult NavigateTo(string url) => new() { SuccessStatus = true, Action = "Navigate", Url = url };

    /// <summary>按 scope + key 选页，从来源行取 id 与 RouteKey.Pass，跳 /view/{ViewCode}?id=。</summary>
    public static CommandResult Open(string scope, int key, object row, object? extras = null)
        => NavigateTo(PageViewLocator.BuildOpenUrl(scope, key, row, extras));

    /// <summary>强类型打开视图：通过视图类型自动解析 ViewCode。</summary>
    public static CommandResult Open<TView>(object id, object? extras = null) where TView : class, new()
        => Open(PageViewLocator.ResolveViewCode<TView>(), id, extras);

    /// <summary>底层：已知 ViewCode 与 id 时直接拼 URL。</summary>
    public static CommandResult Open(string viewCode, object id, object? extras = null)
        => NavigateTo(PageViewLocator.BuildDirectUrl(viewCode, id, extras));
    public static CommandResult Success(string message, bool refresh = false) => new() { SuccessStatus = true, Action = "Toast", Message = message, Severity = "success", RefreshTable = refresh };
    public static CommandResult Error(string message) => Fail(message);
    public static CommandResult Refresh(string? message = null) => new() { SuccessStatus = true, Action = "Refresh", Message = message, Severity = "success", RefreshTable = true };
}

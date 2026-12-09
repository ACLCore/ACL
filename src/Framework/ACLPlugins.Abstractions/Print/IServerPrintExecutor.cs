namespace ACLPlugins.Abstractions.Print
{
    /// <summary>
    /// 服务端打印执行器契约（由支持服务端打印的引擎插件实现，如 BarTender Integration）。
    /// </summary>
    public interface IServerPrintExecutor
    {
        /// <summary>对应的打印引擎标识（与 <see cref="IPrintEngineProvider.Key"/> 一致）。</summary>
        string EngineKey { get; }

        /// <summary>执行一次服务端打印任务。</summary>
        Task<ServerPrintResult> PrintAsync(ServerPrintRequest request, CancellationToken ct = default);
    }

    public sealed record ServerPrintRequest(
        string TemplateCode,
        string TemplateName,
        string FileExtension,
        byte[] TemplateBytes,
        string? PrinterName = null,
        int Copies = 1,
        object? Data = null,
        IReadOnlyDictionary<string, string>? Parameters = null);

    public sealed record ServerPrintResult(
        bool Ok,
        string Message,
        string? JobId = null);
}

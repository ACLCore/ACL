namespace ACLPlugins.Abstractions.Print
{
    /// <summary>
    /// 打印模板内容读写、文件上传下载与服务端打印服务契约。
    /// </summary>
    public interface IPrintTemplateService
    {
        IReadOnlyList<PrintEngineDescriptor> ListEngines();

        Task<PrintTemplateContentResult> GetContentAsync(long id, CancellationToken ct = default);

        Task<PrintTemplateContentResult> GetContentByCodeAsync(string code, CancellationToken ct = default);

        Task SaveContentAsync(long id, string content, CancellationToken ct = default);

        Task<PrintTemplateFileUploadResult> UploadFileAsync(
            long id,
            string fileName,
            Stream content,
            CancellationToken ct = default);

        Task<PrintTemplateFileDownload> DownloadFileAsync(long id, CancellationToken ct = default);

        Task<ServerPrintResult> ExecuteServerPrintAsync(
            long id,
            PrintExecuteInput input,
            CancellationToken ct = default);

        Task<ServerPrintResult> ExecuteServerPrintByCodeAsync(
            string code,
            PrintExecuteInput input,
            CancellationToken ct = default);
    }

    public sealed record PrintEngineDescriptor(
        string Key,
        string Label,
        int Order,
        string FileExtension,
        bool SupportsWebDesign,
        bool SupportsWebPreview,
        bool SupportsFileUpload,
        bool SupportsServerPrint,
        string? DesignerComponentUrl,
        string? ViewerComponentUrl);

    public sealed record PrintTemplateContentResult(
        string Id,
        string Code,
        string Name,
        string Engine,
        string? Category,
        string FileExtension,
        string? Content,
        bool HasFile,
        long FileSize,
        string? DesignerComponentUrl,
        string? ViewerComponentUrl,
        IReadOnlyDictionary<string, object?> ClientOptions);

    public sealed record PrintTemplateFileUploadResult(
        string Id,
        string Code,
        string StorageProfile,
        string StorageKey,
        long FileSize);

    public sealed record PrintTemplateFileDownload(
        string FileName,
        string ContentType,
        byte[] Bytes);

    public sealed record PrintExecuteInput(
        string? PrinterName = null,
        int Copies = 1,
        object? Data = null,
        IReadOnlyDictionary<string, string>? Parameters = null);
}

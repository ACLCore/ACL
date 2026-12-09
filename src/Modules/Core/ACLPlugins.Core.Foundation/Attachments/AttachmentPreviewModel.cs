namespace ACLPlugins.Core.Foundation.Attachments;

public sealed class AttachmentPreviewModel
{
    public string FileId { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Kind { get; set; } = "none";
    public string Message { get; set; } = "";
    public bool Truncated { get; set; }
    public List<AttachmentPreviewSheet> Sheets { get; set; } = new();

    public string InlineUrl => $"/api/attachments/file/{FileId}?inline=1";
    public string DownloadUrl => $"/api/attachments/file/{FileId}";
}

public sealed class AttachmentPreviewSheet
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
}

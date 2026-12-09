namespace ACLPlugins.Core.Foundation.Attachments;

public static class AttachmentPreviewKind
{
    public static string Resolve(string? fileName, string? contentType)
    {
        var ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        var type = (contentType ?? "").ToLowerInvariant();

        if (type.StartsWith("image/") || ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".svg")
            return "image";
        if (type == "application/pdf" || ext == ".pdf")
            return "pdf";
        if (ext is ".xlsx" or ".xls" || type.Contains("spreadsheet") || type.Contains("excel"))
            return "excel";
        if (ext == ".docx" || type.Contains("wordprocessingml"))
            return "docx";
        return "none";
    }

    public static string NoneMessage(string? fileName)
    {
        var ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        return ext == ".doc"
            ? "旧版 Word 请下载后查看。"
            : "此类型不能预览，请下载。";
    }
}

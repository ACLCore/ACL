using System.Text;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 导出文件名：页面名称加用途，都按当前界面语言。
/// </summary>
public static class ExcelDownloadNames
{
    public const string ImportTemplate = "导入模板";
    public const string ImportFailed = "导入失败数据";
    public const string Export = "数据导出";

    public static string Build(string entity, string suffixKey)
    {
        var meta = string.IsNullOrWhiteSpace(entity) ? null : PageViewLocator.GetMeta(entity);
        var title = string.IsNullOrWhiteSpace(meta?.DomainName) ? entity : meta!.DomainName.Trim();
        if (string.IsNullOrWhiteSpace(title)) title = "download";
        var suffix = string.IsNullOrWhiteSpace(suffixKey) ? "download" : UiText.T(suffixKey);
        return Sanitize($"{title}_{suffix}.xlsx");
    }

    public static string ContentDisposition(string entity, string suffixKey)
    {
        var fileName = Build(entity, suffixKey);
        var ascii = AsciiFallback(entity, suffixKey);
        return $"attachment; filename=\"{ascii}\"; filename*=UTF-8''{Uri.EscapeDataString(fileName)}";
    }

    private static string AsciiFallback(string entity, string suffixKey)
    {
        var token = suffixKey switch
        {
            ImportTemplate => "template",
            ImportFailed => "failed",
            Export => "export",
            _ => "download"
        };
        var stem = string.IsNullOrWhiteSpace(entity) ? "download" : entity.Trim();
        return Sanitize($"{stem}_{token}.xlsx");
    }

    private static string Sanitize(string name)
    {
        var buffer = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            buffer.Append(ch is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' or '\r' or '\n' or '\t'
                ? '_'
                : ch);
        }
        return buffer.ToString();
    }
}

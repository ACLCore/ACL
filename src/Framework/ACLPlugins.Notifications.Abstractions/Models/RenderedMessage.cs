namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 已经套过模板变量的标题和正文。通道不再解析占位符。
/// </summary>
public sealed class RenderedMessage
{
    public string Subject { get; init; } = "";
    public string Body { get; init; } = "";

    /// <summary>true 时正文是 HTML。写入前已消毒并保留 cid；站内信显示前再消毒一次。</summary>
    public bool IsHtml { get; init; }

    public IReadOnlyList<NotificationAttachment> Attachments { get; init; } = [];
    public string? TemplateCode { get; init; }
    public string? CorrelationId { get; init; }
    public string? Source { get; init; }
    public string? OrgId { get; init; }
    public string? EnterpriseId { get; init; }
}

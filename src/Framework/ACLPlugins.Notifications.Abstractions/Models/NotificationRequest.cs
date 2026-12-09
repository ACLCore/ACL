namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 一次通知请求。工作流活动和业务代码都走这一份。
/// </summary>
public sealed class NotificationRequest
{
    public string? TemplateCode { get; init; }

    /// <summary>内置通道。与 <see cref="ChannelIds"/> 合并后按字符串 Id 派发。</summary>
    public IReadOnlyList<NotificationChannel> Channels { get; init; } = [];

    /// <summary>稳定通道 Id。未列入 <see cref="NotificationChannel"/> 的适配器只走这里。</summary>
    public IReadOnlyList<string> ChannelIds { get; init; } = [];
    public RecipientSelector Recipients { get; init; } = new();
    public IReadOnlyDictionary<string, object?> Variables { get; init; } =
        new Dictionary<string, object?>();
    public string? SubjectOverride { get; init; }
    public string? BodyOverride { get; init; }

    /// <summary>
    /// null：正文来自模板时沿用模板的 HTML 标记，否则纯文本。
    /// true / false 强制覆盖。
    /// </summary>
    public bool? IsHtml { get; init; }

    /// <summary>邮件和站内信使用。其它通道忽略附件。</summary>
    public IReadOnlyList<NotificationAttachment> Attachments { get; init; } = [];

    /// <summary>调用方幂等键。服务会再拼上通道和收件人摘要。</summary>
    public string? IdempotencyKey { get; init; }

    /// <summary>关联标识，例如工作流实例 Id。</summary>
    public string? CorrelationId { get; init; }

    /// <summary>来源，例如 Workflow / Application。</summary>
    public string? Source { get; init; }

    /// <summary>为 true 时所有通道都当场发送，不入队等待后台。</summary>
    public bool DeliverNow { get; init; }
}

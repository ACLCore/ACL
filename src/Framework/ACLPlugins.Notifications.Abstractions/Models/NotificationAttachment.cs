namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 通知附件。调用方给 <see cref="Content"/> 或已有的 <see cref="StorageKey"/>。
/// 队列载荷只保存 storage key，不把字节写进 Outbox JSON。
/// <see cref="ContentId"/> 非空时，邮件按内嵌资源（cid）发送，站内信可把正文里的 cid 换成图片。
/// </summary>
public sealed class NotificationAttachment
{
    public string FileName { get; init; } = "attachment";

    public string ContentType { get; init; } = "application/octet-stream";

    public byte[]? Content { get; init; }

    public string? StorageKey { get; init; }

    public string? ContentId { get; init; }
}

public static class NotificationAttachmentLimits
{
    public const int DefaultMaxCount = 10;
    public const int DefaultMaxBytes = 8 * 1024 * 1024;
}

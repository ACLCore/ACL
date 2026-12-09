namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 当前用户的站内信。实现留在通知插件，Host 页面经 ForwardShellScoped 注入。
/// 与界面 Toast（<c>IAppNotificationService</c>）无关。
/// </summary>
public interface IInAppInboxService
{
    /// <summary>
    /// 把当前登录标识解析成 <c>SYS_USER.Id</c>。
    /// 传入值可以是 UserCode（例如 admin），也可以是数字 Id。
    /// </summary>
    Task<long?> TryResolveUserIdAsync(string? userIdOrCode, CancellationToken cancellationToken = default);

    Task<int> CountUnreadAsync(long userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InAppMessageItem>> ListAsync(
        long userId,
        bool unreadOnly,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 按文件夹列出。全部、未读、有关联单据都不含已归档；已归档只含已归档；已加星含星标（含已归档的星标）。
    /// </summary>
    Task<IReadOnlyList<InAppMessageItem>> ListAsync(
        long userId,
        InboxFolder folder,
        CancellationToken cancellationToken = default);

    /// <summary>仅当这行属于 <paramref name="userId"/> 时标为已读。</summary>
    Task<bool> MarkReadAsync(long userId, long messageId, CancellationToken cancellationToken = default);

    Task<bool> SetStarredAsync(long userId, long messageId, bool starred, CancellationToken cancellationToken = default);

    Task<bool> SetArchivedAsync(long userId, long messageId, bool archived, CancellationToken cancellationToken = default);

    /// <summary>仅当附件属于 <paramref name="userId"/> 的这封信时返回内容。</summary>
    Task<InAppAttachmentContent?> OpenAttachmentAsync(
        long userId,
        long messageId,
        long attachmentId,
        CancellationToken cancellationToken = default);
}

public enum InboxFolder
{
    All = 0,
    Unread = 1,
    Starred = 2,
    Archived = 3,
    Linked = 4,
    Sent = 5
}

public sealed class InAppMessageItem
{
    public long Id { get; init; }
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public bool IsRead { get; init; }
    public bool IsStarred { get; init; }
    public bool IsArchived { get; init; }
    public string Source { get; init; } = "";
    public string Recipients { get; init; } = "";
    public bool IsOutgoing { get; init; }

    public string? CorrelationId { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool IsHtml { get; init; }
    public IReadOnlyList<InAppAttachmentItem> Attachments { get; init; } = [];
}

public sealed class InAppAttachmentItem
{
    public long Id { get; init; }
    public string FileName { get; init; } = "";
    public string ContentType { get; init; } = "application/octet-stream";
    public string? ContentId { get; init; }
    public long Size { get; init; }
}

public sealed class InAppAttachmentContent
{
    public long Id { get; init; }
    public string FileName { get; init; } = "";
    public string ContentType { get; init; } = "application/octet-stream";
    public string? ContentId { get; init; }
    public byte[] Content { get; init; } = [];

    public bool IsImage => IsPreviewableImage(ContentType);

    public static bool IsPreviewableImage(string? contentType)
    {
        var type = SafeContentType(contentType);
        return type is "image/png" or "image/jpeg" or "image/gif" or "image/webp";
    }

    public static string SafeContentType(string? contentType)
    {
        var type = (contentType ?? "").Trim().ToLowerInvariant();
        var semi = type.IndexOf(';');
        if (semi >= 0)
            type = type[..semi].Trim();
        if (type.Length == 0 || type.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not '/' and not '-' and not '+' and not '.'))
            return "application/octet-stream";
        return type;
    }
}

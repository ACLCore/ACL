namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 通知 HTML 消毒。实现是插件里的单例，Host 页面经 ForwardShellScoped 注入，不要在 Razor 里 new。
/// </summary>
public interface INotificationHtmlSanitizer
{
    /// <summary>
    /// 写入站内信正文或邮件 HTML 之前调用。保留 <c>cid:</c>，供邮件 multipart/related 使用。
    /// </summary>
    string Sanitize(string? html);

    /// <summary>
    /// 阅读窗格输出前再消毒一次。已知图片的 <c>cid:</c> 换成同源附件地址，不使用 data URI。
    /// </summary>
    string SanitizeForInbox(string? html, long messageId, IReadOnlyList<InAppAttachmentItem>? attachments);
}

/// <summary>站内信附件的同源地址。阅读窗格和附件接口共用这一条路径。</summary>
public static class InboxAttachmentUrls
{
    public static string For(long messageId, long attachmentId)
        => $"/api/notifications/inbox/{messageId}/attachments/{attachmentId}";
}

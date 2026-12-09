namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 通道适配器：把已经渲染好的消息交给传输层。在 DI 里追加实现，用 <see cref="ChannelId"/> 识别。
/// </summary>
public interface INotificationChannel
{
    /// <summary>稳定 Id，例如 Email、WeCom。Outbox 和日志按这个字符串记录。</summary>
    string ChannelId { get; }

    /// <summary>当前配置下是按人投递还是群发。企微会随 Webhook / 应用消息切换。</summary>
    NotificationDeliveryMode DeliveryMode { get; }

    Task<ChannelSendResult> SendAsync(
        RenderedMessage message,
        IReadOnlyList<NotificationRecipient> recipients,
        CancellationToken cancellationToken = default);
}

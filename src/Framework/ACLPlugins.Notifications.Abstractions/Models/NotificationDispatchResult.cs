namespace ACLPlugins.Notifications.Abstractions;

public sealed class ChannelDispatchResult
{
    public string ChannelId { get; init; } = "";
    public NotificationChannel Channel { get; init; }
    public NotificationDeliveryMode DeliveryMode { get; init; }
    public string Status { get; init; } = "";
    public string? IdempotencyKey { get; init; }
    public string? Detail { get; init; }
}

/// <summary>
/// <see cref="INotificationService"/> 的返回。
/// <see cref="Accepted"/> 表示有通道入队、发出或等待重试。全部跳过时为 false。
/// <see cref="Delivered"/> 仅在本次调用已经发出时为 true，只入队不算。
/// </summary>
public sealed class NotificationDispatchResult
{
    public bool Accepted { get; init; }
    public bool Delivered { get; init; }
    public string? Detail { get; init; }
    public IReadOnlyList<ChannelDispatchResult> Channels { get; init; } = [];
}

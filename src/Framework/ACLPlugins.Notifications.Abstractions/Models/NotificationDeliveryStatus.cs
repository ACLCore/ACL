namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// Outbox 与单次投递的状态。字符串入库，避免枚举序号漂移。
/// </summary>
public static class NotificationDeliveryStatus
{
    public const string Pending = "Pending";
    public const string Sending = "Sending";
    public const string Sent = "Sent";
    public const string Skipped = "Skipped";
    public const string Failed = "Failed";
    public const string DeadLetter = "DeadLetter";
    public const string Queued = "Queued";
    public const string Duplicate = "Duplicate";
    public const string Unsupported = "Unsupported";
}

namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 单个通道一次发送的结果。瞬时失败可以重试，跳过和永久失败不重试。
/// </summary>
public sealed class ChannelSendResult
{
    public string ResultCode { get; init; } = "";
    public bool IsSuccess { get; init; }
    public bool IsSkipped { get; init; }
    public bool IsTransient { get; init; }
    public string? Error { get; init; }
    public int AcceptedRecipients { get; init; }

    public static ChannelSendResult Sent(int count, string? note = null) => new()
    {
        ResultCode = NotificationDeliveryStatus.Sent,
        IsSuccess = true,
        AcceptedRecipients = count,
        Error = note
    };

    public static ChannelSendResult Skipped(string reason) => new()
    {
        ResultCode = NotificationDeliveryStatus.Skipped,
        IsSkipped = true,
        IsSuccess = true,
        Error = reason
    };

    public static ChannelSendResult TransientFailure(string error) => new()
    {
        ResultCode = "Transient",
        IsTransient = true,
        Error = error
    };

    public static ChannelSendResult PermanentFailure(string error) => new()
    {
        ResultCode = "Permanent",
        Error = error
    };
}

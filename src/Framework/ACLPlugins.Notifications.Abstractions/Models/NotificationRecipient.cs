namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 解析后的一个收件人。没有用户主键时只携带显式邮箱或手机号。
/// </summary>
public sealed class NotificationRecipient
{
    public long? UserId { get; init; }
    public string? DisplayName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }

    /// <summary>
    /// 外部系统身份，键见 <see cref="NotificationExternalIds"/>。
    /// 用户表没有对应列时这里为空，通道按缺失原因跳过，而不是把 UserCode 当成 IM 账号。
    /// </summary>
    public IReadOnlyDictionary<string, string> ExternalIds { get; init; } =
        new Dictionary<string, string>();
}

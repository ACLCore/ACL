namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 稳定通道 Id。新通道实现 <see cref="INotificationChannel"/> 并
/// <c>AddScoped&lt;INotificationChannel, T&gt;()</c>，不必修改 <see cref="NotificationChannel"/>。
/// </summary>
public static class NotificationChannelIds
{
    public const string InApp = "InApp";
    public const string Email = "Email";
    public const string WeCom = "WeCom";
    public const string DingTalk = "DingTalk";
    public const string Sms = "Sms";
    public const string Feishu = "Feishu";
}

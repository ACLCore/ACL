namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 业务通知门面：解析收件人、渲染模板、按通道入队或立即发送。
/// 与 <c>IAppNotificationService</c>（界面 Toast / Dialog）不是同一套服务。
/// </summary>
public interface INotificationService
{
    Task<NotificationDispatchResult> SendAsync(
        NotificationRequest request,
        CancellationToken cancellationToken = default);
}

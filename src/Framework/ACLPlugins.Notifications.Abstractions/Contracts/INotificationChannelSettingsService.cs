namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 通知通道配置页契约。实现留在通知插件，Host Blazor 经 ForwardShellScoped 注入。
/// </summary>
public interface INotificationChannelSettingsService
{
    Task<NotificationChannelSettingsForm> GetAsync(CancellationToken cancellationToken = default);

    Task<NotificationChannelSettingsForm> SaveAsync(
        NotificationChannelSettingsForm form,
        CancellationToken cancellationToken = default);
}

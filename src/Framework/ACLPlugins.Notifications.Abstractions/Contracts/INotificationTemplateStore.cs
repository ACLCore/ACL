namespace ACLPlugins.Notifications.Abstractions;

public sealed class NotificationTemplateContent
{
    public string? Subject { get; init; }
    public string? Body { get; init; }
    public bool IsHtml { get; init; }
}

public interface INotificationTemplateStore
{
    Task<NotificationTemplateContent?> FindAsync(
        string code,
        NotificationChannel channel,
        CancellationToken cancellationToken = default);
}

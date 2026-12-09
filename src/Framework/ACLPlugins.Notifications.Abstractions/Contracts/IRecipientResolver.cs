namespace ACLPlugins.Notifications.Abstractions;

public sealed class RecipientResolution
{
    public IReadOnlyList<NotificationRecipient> Recipients { get; init; } = [];
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>
/// 把用户、角色、部门、原始邮箱、手机号和 IM 账号收成一份去重后的收件人列表。
/// </summary>
public interface IRecipientResolver
{
    Task<RecipientResolution> ResolveAsync(
        RecipientSelector selector,
        CancellationToken cancellationToken = default);
}

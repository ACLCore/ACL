namespace ACLPlugins.Abstractions.Attachments;

/// <summary>
/// 按宿主单据状态禁止删除附件。返回 null 表示允许，返回文字表示拒绝。
/// 由 <c>AttachmentAccess</c> 在管理员放行之前调用，管理员同样受约束。没有匹配宿主的实现时，删除行为不变。
/// </summary>
public interface IAttachmentDeleteGuard
{
    /// <summary>宿主限定名，形如 <c>QMS:QmsInspOrder</c>。</summary>
    string OwnerType { get; }

    Task<string?> CheckDeleteAsync(long ownerId, CancellationToken cancellationToken);
}

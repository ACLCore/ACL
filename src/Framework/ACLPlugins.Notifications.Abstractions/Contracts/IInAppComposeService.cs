namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 当前用户在收件箱里写站内信。实现留在通知插件，Host 页面经 ForwardShellScoped 注入。
/// 只走 <c>InApp</c> 通道，当场写入收件人的收件箱；发件人姓名写进 <c>Source</c>。
/// </summary>
public interface IInAppComposeService
{
    /// <summary>管理员，或具备 <c>CMD.Notifications.Inbox.Send</c>。</summary>
    Task<bool> CanSendAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 按姓名、账号、用户组编码或名称搜索候选收件人。用户按当前会话组织收窄，和发送时的解析一致。
    /// </summary>
    Task<IReadOnlyList<InAppRecipientCandidate>> SearchRecipientsAsync(
        string? query,
        int take = 20,
        CancellationToken cancellationToken = default);

    Task<InAppComposeResult> SendAsync(InAppComposeRequest request, CancellationToken cancellationToken = default);
}

public enum InAppRecipientKind
{
    User = 0,
    Group = 1
}

/// <summary>收件人候选。记录类型，弹窗里的选中集合按值比较。</summary>
public sealed record InAppRecipientCandidate
{
    public InAppRecipientKind Kind { get; init; }

    /// <summary>用户是 <c>SYS_USER.Id</c> 的字符串；用户组是 <c>GroupCode</c>。</summary>
    public string Key { get; init; } = "";

    public string Name { get; init; } = "";

    /// <summary>用户是账号，用户组是编码。</summary>
    public string? Detail { get; init; }

    public string DisplayText => Kind == InAppRecipientKind.Group
        ? $"[组] {Name}" + (string.IsNullOrWhiteSpace(Detail) ? "" : $" ({Detail})")
        : Name + (string.IsNullOrWhiteSpace(Detail) ? "" : $" ({Detail})");
}

public sealed class InAppComposeRequest
{
    public IReadOnlyList<InAppRecipientCandidate> Recipients { get; init; } = [];
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
}

public sealed class InAppComposeResult
{
    public bool Sent { get; init; }

    /// <summary>实际写入收件箱的用户数。</summary>
    public int RecipientCount { get; init; }

    public long? SentId { get; init; }

    public string Message { get; init; } = "";

    /// <summary>解析收件人时的备注，例如跳过的停用用户。</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    public static InAppComposeResult Fail(string message, IReadOnlyList<string>? notes = null)
        => new() { Sent = false, Message = message, Notes = notes ?? [] };
}

namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 收件人选择。用户、角色、组织在发送前解析成具体的人。
/// 原始邮箱、手机号和 IM 账号不查用户表，由调用方直接给出。
/// </summary>
public sealed class RecipientSelector
{
    public IReadOnlyList<long> UserIds { get; init; } = [];
    public IReadOnlyList<string> RoleCodes { get; init; } = [];
    /// <summary>用户组编码（SYS_USER_GROUP.GroupCode）。用户组只聚合人员，和角色无关。</summary>
    public IReadOnlyList<string> GroupCodes { get; init; } = [];
    /// <summary>组织编码。包含该组织及全部下级组织里的成员。</summary>
    public IReadOnlyList<string> OrgCodes { get; init; } = [];
    public IReadOnlyList<string> RawEmails { get; init; } = [];
    public IReadOnlyList<string> RawPhones { get; init; } = [];

    /// <summary>企微 userid。不从用户表猜测。</summary>
    public IReadOnlyList<string> RawWeComUserIds { get; init; } = [];

    /// <summary>钉钉 userid。不从用户表猜测。</summary>
    public IReadOnlyList<string> RawDingTalkUserIds { get; init; } = [];

    /// <summary>飞书 open_id 或 user_id。不从用户表猜测。</summary>
    public IReadOnlyList<string> RawFeishuUserIds { get; init; } = [];
}

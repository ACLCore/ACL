namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// <see cref="NotificationRecipient.ExternalIds"/> 的键，以及用户资料上期望的属性名。
/// SYS_USER 目前只有 Email、Phone，没有下列列；缺字段时跳过该收件人，不查不存在的列。
/// </summary>
public static class NotificationExternalIds
{
    public const string WeCom = "wecom";
    public const string DingTalk = "dingtalk";
    public const string Feishu = "feishu";

    /// <summary>期望的用户属性。当前实体未提供，预留名。</summary>
    public const string WeComUserIdProperty = "WeComUserId";

    /// <summary>期望的用户属性。当前实体未提供，预留名。</summary>
    public const string DingTalkUserIdProperty = "DingTalkUserId";

    /// <summary>期望的用户属性。当前实体未提供，预留名。</summary>
    public const string FeishuUserIdProperty = "FeishuUserId";
}

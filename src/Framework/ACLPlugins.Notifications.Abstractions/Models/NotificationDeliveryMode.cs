using System.ComponentModel.DataAnnotations;

namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 通道怎么把一条消息交出去。群发不能把用户 Id 当成逐人投递。
/// </summary>
public enum NotificationDeliveryMode
{
    /// <summary>按收件人投递。幂等键包含收件人身份。</summary>
    [Display(Name = "个人投递")]
    Personal = 1,

    /// <summary>发到一个群或机器人。幂等键不包含个人 Id。</summary>
    [Display(Name = "群发")]
    Broadcast = 2
}

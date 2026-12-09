using System.ComponentModel.DataAnnotations;

namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 内置通道的便利枚举，名字与 <see cref="NotificationChannelIds"/> 一致。
/// 新通道走字符串 Id 和 DI 注册，不必改这个枚举。
/// </summary>
public enum NotificationChannel
{
    [Display(Name = "邮件")]
    Email = 1,

    [Display(Name = "企微")]
    WeCom = 2,

    [Display(Name = "钉钉")]
    DingTalk = 3,

    [Display(Name = "短信")]
    Sms = 4,

    [Display(Name = "飞书")]
    Feishu = 5,

    /// <summary>站内信。数值避开 0，0 仍表示未指定。</summary>
    [Display(Name = "站内信")]
    InApp = 6
}

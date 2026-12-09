namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 同一 Blazor 页面会话内，收件箱已读变化后通知侧栏刷新未读数。
/// </summary>
public sealed class InAppUnreadSignal
{
    public event Action? Changed;

    public void Notify() => Changed?.Invoke();
}

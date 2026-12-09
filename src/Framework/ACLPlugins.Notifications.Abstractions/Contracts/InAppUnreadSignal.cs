namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 同一条 Blazor 电路内，收件箱已读变化后通知侧栏刷新未读数。
/// </summary>
public sealed class InAppUnreadSignal
{
    public event Action? Changed;

    public void Notify() => Changed?.Invoke();
}

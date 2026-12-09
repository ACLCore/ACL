namespace ACLPlugins.Abstractions.UI;

/// <summary>
/// AiAssistant 向宿主注册可嵌入的聊天面板类型。其它插件按契约取 Type，禁止按程序集名字符串反射。
/// </summary>
public interface IEmbeddedChatPanel
{
    /// <summary>可嵌入的 Blazor 组件类型；助手插件未加载时为 null。</summary>
    Type? ComponentType { get; }
}

/// <summary>
/// Host 在助手插件未加载时的占位，避免设计器因 DI 缺失抛错。
/// </summary>
public sealed class UnavailableEmbeddedChatPanel : IEmbeddedChatPanel
{
    public static UnavailableEmbeddedChatPanel Instance { get; } = new();

    public Type? ComponentType => null;
}

namespace ACLPlugins.Commands;

/// <summary>
/// 命令处理器接口
/// </summary>
public interface ICommandHandler
{
    /// <summary>
    /// 执行逻辑
    /// </summary>
    Task<object?> HandleAsync(string payloadJson);
}

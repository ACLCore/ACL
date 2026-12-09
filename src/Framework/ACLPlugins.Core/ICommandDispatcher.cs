namespace ACLPlugins.Commands;

/// <summary>
/// 命令分发器接口。
/// 负责根据命令名称查找并执行对应的 ICommandHandler。
/// </summary>
public interface ICommandDispatcher
{
    /// <summary>
    /// 分发并执行指定命令。
    /// </summary>
    /// <param name="commandName">命令名称（如 "SyncErp"）。</param>
    /// <param name="payloadJson">JSON 格式的参数字符串。</param>
    /// <returns>包含执行结果的 CommandResult。</returns>
    Task<CommandResult> DispatchAsync(string commandName, string payloadJson);
}

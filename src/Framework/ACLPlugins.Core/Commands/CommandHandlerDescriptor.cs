namespace ACLPlugins.Commands;

/// <summary>
/// 命令处理器登记项。由 <c>AddCommandHandler&lt;T&gt;</c> 写入 DI，供 Dispatcher 按名称查找。
/// </summary>
public interface ICommandHandlerDescriptor
{
    Type HandlerType { get; }
}

/// <summary>
/// 每个 Handler 类型对应一个 Descriptor 实现类型，以便 <c>TryAddEnumerable</c> 可区分。
/// </summary>
public sealed class CommandHandlerDescriptor<THandler> : ICommandHandlerDescriptor
    where THandler : class, ICommandHandler
{
    public Type HandlerType { get; } = typeof(THandler);
}

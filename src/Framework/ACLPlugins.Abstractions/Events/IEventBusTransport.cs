using System;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions.Events;

/// <summary>
/// 分布式事件总线传输层抽象接口（发布 + 竞争消费）。
/// </summary>
public interface IEventBusTransport : IAsyncDisposable
{
    Task PublishAsync(string eventTypeName, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default);

    Task StartConsumingAsync(
        Func<string, ReadOnlyMemory<byte>, CancellationToken, Task> onMessageReceived,
        CancellationToken cancellationToken = default);
}

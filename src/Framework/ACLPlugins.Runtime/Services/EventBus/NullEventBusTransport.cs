using System;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Events;

namespace ACLPlugins.Runtime.Services.EventBus
{
    /// <summary>
    /// 单机模式事件总线空传输层：不收发外部中间件消息，仅保留进程内事件通信，适用于开发或单实例部署。
    /// </summary>
    public class NullEventBusTransport : IEventBusTransport
    {
        public Task PublishAsync(string eventTypeName, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
            => Task.CompletedTask; // 什么都不做

        public Task StartConsumingAsync(
            Func<string, ReadOnlyMemory<byte>, CancellationToken, Task> onMessageReceived,
            CancellationToken cancellationToken = default)
            => Task.Delay(Timeout.Infinite, cancellationToken); // 静默等待，不消费任何消息

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

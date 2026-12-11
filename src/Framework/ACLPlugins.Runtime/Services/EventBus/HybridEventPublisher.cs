using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Events;
using Microsoft.Extensions.Logging;
using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Runtime.Services.EventBus
{
    /// <summary>
    /// 混合事件发布者：发布事件时先经 <see cref="DynamicEventPublisher"/> 进程内广播，再通过 <see cref="IEventBusTransport"/> 发送至远程消息中间件。
    /// </summary>
    public class HybridEventPublisher : IEventPublisher
    {
        private readonly DynamicEventPublisher _inProcessPublisher;
        private readonly IEventBusTransport _transport;
        private readonly ILogger<HybridEventPublisher> _logger;

        public HybridEventPublisher(
            DynamicEventPublisher inProcessPublisher,
            IEventBusTransport transport,
            ILogger<HybridEventPublisher> logger)
        {
            _inProcessPublisher = inProcessPublisher;
            _transport = transport;
            _logger = logger;
        }

        public async Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
            where TEvent : IEvent
        {
            var eventTypeName = typeof(TEvent).FullName!;

            // 1. 如果是单机模式，直接进行进程内广播（避免没有中间件时事件丢失）
            if (_transport is NullEventBusTransport)
            {
                await _inProcessPublisher.PublishAsync(@event, cancellationToken);
                return;
            }

            // 2. 通过传输层发布到远程中间件（RabbitMQ/Redis/...）
            try
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(@event, ACLPlugins.Abstractions.Json.AclJsonDefaults.OptionsFor(typeof(TEvent)));
                await _transport.PublishAsync(eventTypeName, payload, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 远程发布失败时降级为进程内广播，确保本节点订阅者仍能收到事件
                _logger.LogError(ex,
                    "[EventBus] Remote transport publish failed for {EventType}. Falling back to in-process dispatch.",
                    eventTypeName);
                await _inProcessPublisher.PublishAsync(@event, cancellationToken);
            }
        }
    }
}

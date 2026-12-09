using ACLPlugins.Abstractions.Events;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Runtime.Services.EventBus
{
    /// <summary>
    /// 基于 RabbitMQ 的 <see cref="IEventBusTransport"/> 传输层实现，封装事件发布、消费重试与死信队列处理。
    /// </summary>
    public class RabbitMqEventBusTransport : IEventBusTransport
    {
        private readonly IConnection _connection;
        private readonly ILogger<RabbitMqEventBusTransport> _logger;
        private readonly int _maxRetries;
        private readonly TimeSpan _retryDelay;
        private const string ExchangeName = "acl.events";
        private const string QueueName = "acl.events.queue";
        private const string DeadLetterQueueName = "acl.events.dlq";
        private const string HeaderEventType = "x-event-type";
        private const string HeaderRetryCount = "x-retry-count";
        private const string HeaderErrorType = "x-error-type";

        public RabbitMqEventBusTransport(
            IConnection connection,
            ILogger<RabbitMqEventBusTransport> logger,
            int maxRetries = 5,
            TimeSpan? retryDelay = null)
        {
            _connection = connection;
            _logger = logger;
            _maxRetries = Math.Max(1, maxRetries);
            _retryDelay = retryDelay ?? TimeSpan.FromSeconds(1);
        }

        public async Task PublishAsync(string eventTypeName, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
        {
            await using var channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

            await channel.ExchangeDeclareAsync(
                exchange: ExchangeName,
                type: ExchangeType.Topic,
                durable: true,
                autoDelete: false,
                cancellationToken: cancellationToken);

            var props = new BasicProperties
            {
                DeliveryMode = DeliveryModes.Persistent,
                ContentType = "application/json",
                Headers = new Dictionary<string, object?>
                {
                    ["x-event-type"] = eventTypeName
                }
            };

            await channel.BasicPublishAsync(
                exchange: ExchangeName,
                routingKey: eventTypeName,
                mandatory: false,
                basicProperties: props,
                body: payload,
                cancellationToken: cancellationToken);

            _logger.LogDebug("[RabbitMQ] Published {EventType}", eventTypeName);
        }

        public async Task StartConsumingAsync(
            Func<string, ReadOnlyMemory<byte>, CancellationToken, Task> onMessageReceived,
            CancellationToken cancellationToken = default)
        {
            await using var channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

            await channel.ExchangeDeclareAsync(ExchangeName, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(QueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(DeadLetterQueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(QueueName, ExchangeName, routingKey: "#", cancellationToken: cancellationToken);
            await channel.BasicQosAsync(0, 10, false, cancellationToken: cancellationToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, args) =>
            {
                string? eventTypeName = null;
                try
                {
                    if (args.BasicProperties.Headers?.TryGetValue(HeaderEventType, out var typeObj) == true)
                    {
                        eventTypeName = typeObj switch
                        {
                            byte[] tb => Encoding.UTF8.GetString(tb),
                            string s => s,
                            _ => typeObj?.ToString()
                        };
                    }

                    if (!string.IsNullOrEmpty(eventTypeName))
                    {
                        await onMessageReceived(eventTypeName, args.Body, cancellationToken);
                    }

                    // 业务已执行成功，使用 CancellationToken.None 完成 ACK，避免停机瞬间误走 Nack(requeue) 导致重复投递
                    await channel.BasicAckAsync(args.DeliveryTag, false, CancellationToken.None);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    await TryNackSafelyAsync(channel, args.DeliveryTag, eventTypeName);
                }
                catch (Exception ex)
                {
                    var nextAttempt = ReadRetryCount(args.BasicProperties.Headers) + 1;
                    var headers = new Dictionary<string, object?>
                    {
                        [HeaderRetryCount] = nextAttempt
                    };
                    if (!string.IsNullOrEmpty(eventTypeName))
                    {
                        headers[HeaderEventType] = Encoding.UTF8.GetBytes(eventTypeName);
                    }

                    if (nextAttempt >= _maxRetries)
                    {
                        headers[HeaderErrorType] = ex.GetType().FullName ?? ex.GetType().Name;
                        _logger.LogError(ex,
                            "[RabbitMQ] Message type '{Type}' failed {Attempt}/{Max} times; routing to DLQ '{Dlq}'.",
                            eventTypeName ?? "unknown", nextAttempt, _maxRetries, DeadLetterQueueName);

                        await RepublishAndAckOrNackAsync(
                            channel, args.DeliveryTag, DeadLetterQueueName, headers, args.Body, eventTypeName, cancellationToken);
                    }
                    else
                    {
                        _logger.LogError(ex,
                            "[RabbitMQ] Error processing message type '{Type}' (attempt {Attempt}/{Max}); scheduling retry.",
                            eventTypeName ?? "unknown", nextAttempt, _maxRetries);

                        if (_retryDelay > TimeSpan.Zero)
                        {
                            try
                            {
                                await Task.Delay(_retryDelay, cancellationToken);
                            }
                            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                            {
                                await TryNackSafelyAsync(channel, args.DeliveryTag, eventTypeName);
                                return;
                            }
                        }

                        if (cancellationToken.IsCancellationRequested)
                        {
                            await TryNackSafelyAsync(channel, args.DeliveryTag, eventTypeName);
                            return;
                        }

                        await RepublishAndAckOrNackAsync(
                            channel, args.DeliveryTag, QueueName, headers, args.Body, eventTypeName, cancellationToken);
                    }
                }
            };

            await channel.BasicConsumeAsync(QueueName, autoAck: false, consumer: consumer, cancellationToken: cancellationToken);

            _logger.LogInformation("[RabbitMQ] Consumer started on queue '{Queue}'", QueueName);
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        private async Task RepublishAndAckOrNackAsync(
            IChannel channel,
            ulong deliveryTag,
            string targetQueue,
            Dictionary<string, object?> headers,
            ReadOnlyMemory<byte> body,
            string? eventTypeName,
            CancellationToken cancellationToken)
        {
            var props = new BasicProperties
            {
                DeliveryMode = DeliveryModes.Persistent,
                ContentType = "application/json",
                Headers = headers
            };

            try
            {
                await channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: targetQueue,
                    mandatory: false,
                    basicProperties: props,
                    body: body,
                    cancellationToken: cancellationToken);
            }
            catch (Exception publishEx)
            {
                _logger.LogError(publishEx,
                    "[RabbitMQ] Failed to route message type '{Type}' to '{Queue}'; falling back to Nack(requeue).",
                    eventTypeName ?? "unknown", targetQueue);
                await TryNackSafelyAsync(channel, deliveryTag, eventTypeName);
                return;
            }

            try
            {
                // 副本已成功入队，用 CancellationToken.None 确认原消息，避免停机竞态导致重复消息
                await channel.BasicAckAsync(deliveryTag, false, CancellationToken.None);
            }
            catch (Exception ackEx)
            {
                _logger.LogWarning(ackEx,
                    "[RabbitMQ] Failed to ACK original message type '{Type}' after routing to '{Queue}'.",
                    eventTypeName ?? "unknown", targetQueue);
            }
        }

        private async Task TryNackSafelyAsync(IChannel channel, ulong deliveryTag, string? eventTypeName)
        {
            try
            {
                await channel.BasicNackAsync(deliveryTag, false, requeue: true, CancellationToken.None);
            }
            catch (Exception nackEx)
            {
                _logger.LogWarning(nackEx,
                    "[RabbitMQ] Failed to Nack message type '{Type}' (channel may already be closing).",
                    eventTypeName ?? "unknown");
            }
        }

        private static int ReadRetryCount(IDictionary<string, object?>? headers)
        {
            if (headers == null || !headers.TryGetValue(HeaderRetryCount, out var raw) || raw == null)
            {
                return 0;
            }

            try
            {
                return raw switch
                {
                    int i => i,
                    long l => (int)l,
                    byte[] b => int.TryParse(Encoding.UTF8.GetString(b), out var parsed) ? parsed : 0,
                    string s => int.TryParse(s, out var parsed) ? parsed : 0,
                    IConvertible c => Convert.ToInt32(c),
                    _ => 0
                };
            }
            catch
            {
                return 0;
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

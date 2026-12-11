using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Events;
using ACLPlugins.Runtime.Services.Shell;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Runtime.Services.EventBus
{
    /// <summary>
    /// 事件总线消费者后台服务：通过 <see cref="IEventBusTransport"/> 监听远程中间件消息，反序列化后交由 <see cref="DynamicEventPublisher"/> 分发给本机存活插件。
    /// </summary>
    public class EventBusConsumerService : BackgroundService
    {
        private readonly IEventBusTransport _transport;
        private readonly DynamicEventPublisher _inProcessPublisher;
        private readonly ILogger<EventBusConsumerService> _logger;
        private readonly Dictionary<string, Type> _eventTypeRegistry;

        // 按 Shell 代际弱表缓存事件分发委托：(publisher, shell, event, token) -> Task
        // 插件重载后旧 Shell 释放即自动回收，避免在 PluginTypeCaches.ResetAll() 竞态中回写导致旧插件 ALC 无法回收。
        private static readonly ConditionalWeakTable<ShellContext, ConcurrentDictionary<Type, Func<DynamicEventPublisher, ShellContext, IEvent, CancellationToken, Task>>> _eventPublishInvokers = new();

        public EventBusConsumerService(
            IEventBusTransport transport,
            DynamicEventPublisher inProcessPublisher,
            ILogger<EventBusConsumerService> logger)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _inProcessPublisher = inProcessPublisher ?? throw new ArgumentNullException(nameof(inProcessPublisher));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _eventTypeRegistry = BuildEventTypeRegistry();
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("[EventBus] EventBusConsumerService started. Subscribing to transport...");

            try
            {
                await _transport.StartConsumingAsync(OnMessageReceivedAsync, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[EventBus] Error while subscribing to event bus transport.");
            }
        }

        private async Task OnMessageReceivedAsync(
            string eventTypeName,
            ReadOnlyMemory<byte> payload,
            CancellationToken cancellationToken)
        {
            using var traceScope = ACLPlugins.Abstractions.Routing.AclTrace.StartOperation("ACL.EventBusMessage"); // 后台任务入口：每条消息一个追踪号

            // 在同一代 Shell 租约内完成类型解析、反序列化与 Handler 派发，消除插件重载竞态导致的跨 ALC 匹配失败
            var (shell, lease) = _inProcessPublisher.AcquireShellForRemoteDispatch(eventTypeName);
            using var _ = lease;

            if (!_eventTypeRegistry.TryGetValue(eventTypeName, out var eventType))
            {
                eventType = DynamicEventPublisher.ResolvePluginEventType(shell, eventTypeName);
                if (eventType == null)
                {
                    _logger.LogWarning("[EventBus] Unknown event type '{EventType}'. Not registered.", eventTypeName);
                    throw new InvalidOperationException($"Unknown event type '{eventTypeName}'.");
                }
            }

            var eventObj = JsonSerializer.Deserialize(payload.Span, eventType, ACLPlugins.Abstractions.Json.AclJsonDefaults.OptionsFor(eventType));
            if (eventObj is not IEvent @event)
            {
                _logger.LogWarning("[EventBus] Failed to deserialize '{EventType}'.", eventTypeName);
                throw new InvalidOperationException($"Failed to deserialize event '{eventTypeName}'.");
            }

            _logger.LogInformation("[EventBus] Received remote event {EventType}. Dispatching to local plugins...", eventTypeName);

            // 使用按代际隔离的预编译表达式树委托分发（零反射）
            var generationCache = _eventPublishInvokers.GetOrCreateValue(shell);
            var publishInvoker = generationCache.GetOrAdd(eventType, CreateEventPublishInvoker);
            // 远端事件没有登录用户，按系统代码处理：显式全量穿透行范围。
            using var loadAll = ACLPlugins.Security.DataAuthContext.LoadAll("远端事件没有登录用户，按系统代码处理：显式全量穿透行范围。");
            await publishInvoker(_inProcessPublisher, shell, @event, cancellationToken).ConfigureAwait(false);
        }

        private static Func<DynamicEventPublisher, ShellContext, IEvent, CancellationToken, Task> CreateEventPublishInvoker(Type eventType)
        {
            var method = typeof(DynamicEventPublisher).GetMethod(
                    nameof(DynamicEventPublisher.PublishStrictInShellAsync),
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .MakeGenericMethod(eventType);

            var pPublisher = Expression.Parameter(typeof(DynamicEventPublisher), "pub");
            var pShell = Expression.Parameter(typeof(ShellContext), "shell");
            var pEvent = Expression.Parameter(typeof(IEvent), "evt");
            var pCt = Expression.Parameter(typeof(CancellationToken), "ct");

            var castEvent = Expression.Convert(pEvent, eventType);
            var call = Expression.Call(pPublisher, method, pShell, castEvent, pCt);

            return Expression.Lambda<Func<DynamicEventPublisher, ShellContext, IEvent, CancellationToken, Task>>(
                call, pPublisher, pShell, pEvent, pCt).Compile();
        }

        private static Dictionary<string, Type> BuildEventTypeRegistry()
        {
            var registry = new Dictionary<string, Type>(StringComparer.Ordinal);
            var scanned = new HashSet<Assembly>();
            var candidates = new List<Assembly> { typeof(IEvent).Assembly };
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (CollectibleAssemblyLoadContext.IsHostSharedAssembly(asm.GetName().Name))
                {
                    candidates.Add(asm);
                }
            }

            foreach (var asm in candidates)
            {
                if (!scanned.Add(asm)) continue;
                Type[] types;
                try
                {
                    types = asm.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = Array.FindAll(ex.Types, t => t != null)!;
                }

                foreach (var type in types)
                {
                    if (typeof(IEvent).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract && !string.IsNullOrEmpty(type.FullName))
                    {
                        registry[type.FullName] = type;
                    }
                }
            }
            return registry;
        }
    }
}

using ACLPlugins.Abstractions;
using ACLPlugins.Runtime.Services.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Runtime.Services
{
    public class DynamicEventPublisher : IEventPublisher
    {
        private readonly IShellHost _shellHost;
        private readonly ILogger<DynamicEventPublisher> _logger;

        public DynamicEventPublisher(IShellHost shellHost, ILogger<DynamicEventPublisher> logger)
        {
            _shellHost = shellHost;
            _logger = logger;
        }

        public Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
            where TEvent : IEvent
            => DispatchAsync(@event, throwOnError: false, cancellationToken);

        internal Task PublishStrictInShellAsync<TEvent>(ShellContext shell, TEvent @event, CancellationToken cancellationToken = default)
            where TEvent : IEvent
            => DispatchInShellAsync(shell, @event, throwOnError: true, cancellationToken);

        internal (ShellContext Shell, ShellLease Lease) AcquireShellForRemoteDispatch(string eventTypeName)
        {
            var generation = ActiveGeneration.Take(_shellHost);
            if (generation.Shell?.ServiceProvider == null)
            {
                _logger.LogWarning(
                    "[EventBus] No active shell; deferring remote dispatch for {EventName}.",
                    eventTypeName);
                throw new InvalidOperationException($"No active shell available for event '{eventTypeName}'.");
            }

            if (generation.Lease == null)
            {
                _logger.LogWarning(
                    "[EventBus] Shell is switching; deferring remote dispatch for {EventName}.",
                    eventTypeName);
                throw new InvalidOperationException($"Active shell is switching for event '{eventTypeName}'.");
            }

            return (generation.Shell, generation.Lease);
        }

        internal static Type? ResolvePluginEventType(ShellContext shell, string eventTypeName)
        {
            foreach (var plugin in shell.LoadedPlugins)
            {
                if (plugin.State != PluginState.Active || plugin.PluginAssembly == null) continue;
                var type = plugin.PluginAssembly.GetType(eventTypeName, throwOnError: false);
                if (type != null && typeof(IEvent).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
                {
                    return type;
                }
            }
            return null;
        }

        private async Task DispatchAsync<TEvent>(TEvent @event, bool throwOnError, CancellationToken cancellationToken)
            where TEvent : IEvent
        {
            var eventName = typeof(TEvent).Name;
            var generation = ActiveGeneration.Take(_shellHost);
            if (generation.Shell?.ServiceProvider == null)
            {
                _logger.LogWarning(
                    "[EventBus] No active shell; skipping in-process dispatch for {EventName}.",
                    eventName);
                if (throwOnError)
                    throw new InvalidOperationException($"No active shell available for event '{eventName}'.");
                return;
            }

            if (generation.Lease == null)
            {
                _logger.LogWarning(
                    "[EventBus] Shell is switching; skipping in-process dispatch for {EventName}.",
                    eventName);
                if (throwOnError)
                    throw new InvalidOperationException($"Active shell is switching for event '{eventName}'.");
                return;
            }

            using var _ = generation.Lease;
            await DispatchInShellAsync(generation.Shell, @event, throwOnError, cancellationToken);
        }

        private async Task DispatchInShellAsync<TEvent>(ShellContext shell, TEvent @event, bool throwOnError, CancellationToken cancellationToken)
            where TEvent : IEvent
        {
            var eventName = typeof(TEvent).Name;
            IServiceScope? scope = null;
            List<Exception>? failures = null;
            try
            {
                scope = shell.ServiceProvider.CreateScope();
                var handlers = scope.ServiceProvider.GetServices<IEventHandler<TEvent>>();

                foreach (var handler in handlers)
                {
                    try
                    {
                        _logger.LogDebug(
                            "[EventBus] Dispatching {EventName} to handler {HandlerType}",
                            eventName, handler.GetType().Name);

                        await handler.HandleAsync(@event, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "[EventBus] Handler {HandlerType} threw while handling {EventName}.",
                            handler.GetType().Name, eventName);
                        if (throwOnError)
                        {
                            failures ??= new List<Exception>();
                            failures.Add(ex);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "[EventBus] Failed to create scope or resolve handlers for {EventName}.",
                    eventName);
                if (throwOnError) throw;
            }
            finally
            {
                scope?.Dispose();
            }

            if (failures is { Count: 1 })
            {
                ExceptionDispatchInfo.Capture(failures[0]).Throw();
            }
            else if (failures is { Count: > 1 })
            {
                throw new AggregateException($"Multiple handlers failed while processing '{eventName}'.", failures);
            }
        }
    }
}

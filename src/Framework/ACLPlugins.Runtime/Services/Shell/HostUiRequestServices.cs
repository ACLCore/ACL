using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// Blazor 页面会话命令执行期间，将 Host 请求作用域暴露给 Shell 内的 BridgeHostScoped 服务（如 IDialogService）。
    /// 使用栈以支持嵌套 / 重叠调度时的作用域恢复。
    /// </summary>
    public static class HostUiRequestServices
    {
        private static readonly AsyncLocal<Stack<IServiceProvider>?> Current = new();

        public static IServiceProvider? CurrentServices =>
            Current.Value is { Count: > 0 } stack ? stack.Peek() : null;

        public static IDisposable Push(IServiceProvider services)
        {
            var stack = Current.Value ??= new Stack<IServiceProvider>();
            stack.Push(services);
            return new Scope(stack);
        }

        private sealed class Scope : IDisposable
        {
            private readonly Stack<IServiceProvider> _stack;
            private bool _disposed;

            public Scope(Stack<IServiceProvider> stack) => _stack = stack;

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_stack.Count > 0)
                {
                    _stack.Pop();
                }

                if (_stack.Count == 0)
                {
                    Current.Value = null;
                }
            }
        }
    }
}

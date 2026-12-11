using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using ACLPlugins.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// <see cref="ShellServiceForwarding.ForwardShellScoped{TService}"/> 的转发代理，不持有插件实例。
    /// 页面会话里组件的异步调用会在 await 处交错，所以返回 Task 的调用各开一个操作作用域，调用期间兼作 <see cref="AppServices.Current"/>；
    /// HTTP 请求和同步成员用请求或页面会话的作用域。见设计决定 0006。
    /// </summary>
    public class ShellForwardingProxy<TService> : DispatchProxy where TService : class
    {
        private static readonly MethodInfo OwnResultMethod =
            typeof(ShellForwardingProxy<TService>).GetMethod(nameof(OwnResultAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

        private static readonly MethodInfo OwnValueTaskResultMethod =
            typeof(ShellForwardingProxy<TService>).GetMethod(nameof(OwnValueTaskResultAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

        private ShellScopeHolder _holder = null!;
        private IServiceProvider _hostServices = null!;

        internal static TService Create(ShellScopeHolder holder, IServiceProvider hostServices)
        {
            var proxy = Create<TService, ShellForwardingProxy<TService>>();
            var self = (ShellForwardingProxy<TService>)(object)proxy;
            self._holder = holder;
            self._hostServices = hostServices;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            var returnType = targetMethod.ReturnType;
            var isTask = typeof(Task).IsAssignableFrom(returnType);
            var isVoidValueTask = returnType == typeof(ValueTask);
            var isGenericValueTask = returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(ValueTask<>);

            if ((!isTask && !isVoidValueTask && !isGenericValueTask) || _holder.IsRequest)
                return Call(ShellServiceForwarding.ResolveFromShell<TService>(_hostServices), targetMethod, args);

            var operation = _holder.CreateOperationScope();
            var ambient = AppServices.Current;
            try
            {
                AppServices.Current = operation.ServiceProvider;
                var target = ShellServiceForwarding.ResolveFromShell<TService>(operation.ServiceProvider, _hostServices);
                var rawResult = Call(target, targetMethod, args)!;

                if (isTask)
                {
                    var task = (Task)rawResult;
                    return returnType.IsGenericType
                        ? OwnResultMethod.MakeGenericMethod(returnType.GetGenericArguments()[0])
                            .Invoke(null, new object[] { task, operation })
                        : OwnAsync(task, operation);
                }

                if (isVoidValueTask)
                {
                    return OwnValueTaskAsync((ValueTask)rawResult, operation);
                }

                return OwnValueTaskResultMethod.MakeGenericMethod(returnType.GetGenericArguments()[0])
                    .Invoke(null, new object[] { rawResult, operation });
            }
            catch
            {
                operation.Dispose();
                throw;
            }
            finally
            {
                AppServices.Current = ambient;
            }
        }

        private static object? Call(TService target, MethodInfo method, object?[]? args)
        {
            try
            {
                return method.Invoke(target, args);
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }

        private static async Task OwnAsync(Task task, IServiceScope operation)
        {
            using (operation) await task.ConfigureAwait(false);
        }

        private static async Task<T> OwnResultAsync<T>(Task task, IServiceScope operation)
        {
            using (operation) return await ((Task<T>)task).ConfigureAwait(false);
        }

        private static async ValueTask OwnValueTaskAsync(ValueTask valueTask, IServiceScope operation)
        {
            using (operation) await valueTask.ConfigureAwait(false);
        }

        private static async ValueTask<T> OwnValueTaskResultAsync<T>(ValueTask<T> valueTask, IServiceScope operation)
        {
            using (operation) return await valueTask.ConfigureAwait(false);
        }
    }
}

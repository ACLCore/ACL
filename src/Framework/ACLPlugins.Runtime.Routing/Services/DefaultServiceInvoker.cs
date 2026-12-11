using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ACLPlugins.Runtime.Routing.Services
{
    /// <summary>
    /// 调用插件接口方法。用弱引用表缓存编译后的委托，避免插件卸载后类型被宿主一直抓着不放。
    /// </summary>
    public class DefaultServiceInvoker : IServiceInvoker
    {
        private readonly ILogger<DefaultServiceInvoker> _logger;
        private readonly ConditionalWeakTable<MethodInfo, Func<object, object?[], object?>> _compiledMethods = new();
        private readonly ConditionalWeakTable<Type, Func<object, Task<object?>>> _valueTaskAdapters = new();

        public DefaultServiceInvoker(ILogger<DefaultServiceInvoker> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<object?> InvokeAsync(
            ApiFunctionInfo function,
            object?[] parameters,
            IServiceProvider serviceProvider)
        {
            if (function == null) throw new ArgumentNullException(nameof(function));
            if (serviceProvider == null) throw new ArgumentNullException(nameof(serviceProvider));

            var instance = ActivatorUtilities.GetServiceOrCreateInstance(serviceProvider, function.ServiceType);
            if (instance is ApiEndpoint endpoint)
            {
                endpoint.AttachContext(serviceProvider);
            }

            var invoker = _compiledMethods.GetValue(function.MethodInfo, CompileMethod);
            var result = invoker(instance, parameters);

            var declaredReturn = function.MethodInfo.ReturnType;

            if (result is Task task)
            {
                await task.ConfigureAwait(false);
                if (!declaredReturn.IsGenericType)
                {
                    return null;
                }

                return declaredReturn.GetProperty("Result")?.GetValue(task);
            }

            if (result is ValueTask voidValueTask)
            {
                await voidValueTask.ConfigureAwait(false);
                return null;
            }

            if (result != null && declaredReturn.IsGenericType && declaredReturn.GetGenericTypeDefinition() == typeof(ValueTask<>))
            {
                var adapter = _valueTaskAdapters.GetValue(declaredReturn, BuildValueTaskAdapter);
                return await adapter(result).ConfigureAwait(false);
            }

            return result;
        }

        private static Func<object, Task<object?>> BuildValueTaskAdapter(Type valueTaskType)
        {
            var payloadType = valueTaskType.GetGenericArguments()[0];
            var helper = typeof(DefaultServiceInvoker)
                .GetMethod(nameof(AwaitGenericValueTaskAsync), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(payloadType);

            var boxedParam = Expression.Parameter(typeof(object), "boxedValueTask");
            var castValueTask = Expression.Convert(boxedParam, valueTaskType);
            var call = Expression.Call(helper, castValueTask);
            return Expression.Lambda<Func<object, Task<object?>>>(call, boxedParam).Compile();
        }

        private static async Task<object?> AwaitGenericValueTaskAsync<T>(ValueTask<T> valueTask)
            => await valueTask.ConfigureAwait(false);

        private Func<object, object?[], object?> CompileMethod(MethodInfo method)
        {
            try
            {
                var instanceParam = Expression.Parameter(typeof(object), "instance");
                var argsParam = Expression.Parameter(typeof(object?[]), "args");

                var instanceCast = Expression.Convert(instanceParam, method.DeclaringType!);
                var parameters = method.GetParameters();
                var argExpressions = new Expression[parameters.Length];

                for (int i = 0; i < parameters.Length; i++)
                {
                    var paramType = parameters[i].ParameterType;
                    var argAccess = Expression.ArrayIndex(argsParam, Expression.Constant(i));
                    argExpressions[i] = Expression.Convert(argAccess, paramType);
                }

                var methodCall = Expression.Call(instanceCast, method, argExpressions);

                Expression resultConvert;
                if (method.ReturnType == typeof(void))
                {
                    resultConvert = Expression.Block(methodCall, Expression.Constant(null, typeof(object)));
                }
                else
                {
                    resultConvert = Expression.Convert(methodCall, typeof(object));
                }

                var lambda = Expression.Lambda<Func<object, object?[], object?>>(
                    resultConvert, instanceParam, argsParam);

                return lambda.Compile();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[ServiceInvoker] 编译方法 {MethodName} 失败，将回退到反射调用", method.Name);
                return (instance, args) => method.Invoke(instance, args);
            }
        }
    }
}

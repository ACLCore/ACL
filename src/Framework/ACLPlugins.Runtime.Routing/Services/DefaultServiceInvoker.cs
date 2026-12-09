using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace ACLPlugins.Runtime.Routing.Services
{
    /// <summary>
    /// 默认服务调用器实现（基于表达式树预编译，具备近原生的高性能调用能力）
    /// </summary>
    public class DefaultServiceInvoker : IServiceInvoker
    {
        private readonly ILogger<DefaultServiceInvoker> _logger;
        private readonly ConcurrentDictionary<MethodInfo, Func<object, object?[], object?>> _compiledMethods = new();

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

            // 1. 从 DI 容器解析或创建服务实例（支持构造函数注入）
            var instance = ActivatorUtilities.GetServiceOrCreateInstance(serviceProvider, function.ServiceType);

            // 如果继承了 PluginEndpoint，自动注入当前请求的作用域容器上下文
            if (instance is ApiEndpoint endpoint)
            {
                endpoint.AttachContext(serviceProvider);
            }

            // 2. 获取或编译方法调用委托
            var invoker = _compiledMethods.GetOrAdd(function.MethodInfo, CompileMethod);

            // 3. 执行调用
            var result = invoker(instance, parameters);

            // 4. 处理异步返回值 Task / Task<T> / ValueTask
            if (result is Task task)
            {
                await task.ConfigureAwait(false);

                var resultProp = task.GetType().GetProperty("Result");
                if (resultProp != null)
                {
                    return resultProp.GetValue(task);
                }

                return null; // Task（无返回值）
            }

            return result;
        }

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

using System;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework.Validation;

namespace ACLPlugins.Data.Operations.Pipeline
{
    /// <summary>
    /// 调用实体 <see cref="BusinessRulesAttribute"/> 指向的规则类。
    /// <c>OnSavingAsync</c> 必须有；<c>OnAggregateSavedAsync</c> 可选，主表和子表都写完后调用。
    /// </summary>
    public static class BusinessRules
    {
        private static readonly ConditionalWeakTable<Type, Func<object, DataAction, IServiceProvider, Task>> OnSaving = new();
        private static readonly ConditionalWeakTable<Type, Func<object, DataAction, IServiceProvider, Task>> OnAggregateSaved = new();

        public static Task OnSavingAsync(object entity, DataAction action, IServiceProvider sp)
            => OnSaving.GetValue(entity.GetType(), t => Build(t, "OnSavingAsync", required: true))(entity, action, sp);

        public static Task OnAggregateSavedAsync(object entity, DataAction action, IServiceProvider sp)
            => OnAggregateSaved.GetValue(entity.GetType(), t => Build(t, "OnAggregateSavedAsync", required: false))(entity, action, sp);

        private static Func<object, DataAction, IServiceProvider, Task> Build(Type entityType, string methodName, bool required)
        {
            var attr = entityType.GetCustomAttribute<BusinessRulesAttribute>(inherit: true);
            if (attr == null)
                return static (_, _, _) => Task.CompletedTask;

            var method = attr.RulesType.GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                new[] { entityType, typeof(DataAction), typeof(IServiceProvider) },
                modifiers: null);

            if (method == null || !typeof(Task).IsAssignableFrom(method.ReturnType))
            {
                if (!required)
                    return static (_, _, _) => Task.CompletedTask;
                throw new InvalidOperationException(
                    $"{attr.RulesType.FullName} 缺少 public static Task {methodName}({entityType.Name}, DataAction, IServiceProvider)。");
            }

            var entity = Expression.Parameter(typeof(object), "entity");
            var action = Expression.Parameter(typeof(DataAction), "action");
            var sp = Expression.Parameter(typeof(IServiceProvider), "sp");
            var call = Expression.Call(method, Expression.Convert(entity, entityType), action, sp);
            return Expression.Lambda<Func<object, DataAction, IServiceProvider, Task>>(
                Expression.Convert(call, typeof(Task)), entity, action, sp).Compile();
        }
    }

    internal sealed class BusinessRulesMiddleware : ISaveMiddleware
    {
        public static readonly BusinessRulesMiddleware Instance = new();

        public async Task InvokeAsync(SaveContext context, SaveDelegate next)
        {
            await BusinessRules.OnSavingAsync(context.Entity, context.Action, context.ServiceProvider);
            await next(context);
        }
    }
}

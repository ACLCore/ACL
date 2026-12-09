using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ACLPlugins.Commands;

public static class CommandServiceCollectionExtensions
{
    /// <summary>特殊场景显式登记一个命令；模块内带 Command 特性的处理器由加载器自动登记。</summary>
    public static IServiceCollection AddCommandHandler<THandler>(this IServiceCollection services)
        where THandler : class, ICommandHandler
        => Register(services, typeof(THandler));

    /// <summary>仅发现当前模块内带 Command 特性的具体处理器。每代容器独立登记，不实例化 Handler。</summary>
    public static IServiceCollection AddCommandHandlers(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        foreach (var type in assembly.GetTypes().Where(type => type.IsClass && !type.IsAbstract
            && !type.ContainsGenericParameters && typeof(ICommandHandler).IsAssignableFrom(type)
            && type.IsDefined(typeof(CommandAttribute), inherit: false)))
            Register(services, type);
        return services;
    }

    private static IServiceCollection Register(IServiceCollection services, Type handlerType)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton(typeof(ICommandHandlerDescriptor),
            typeof(CommandHandlerDescriptor<>).MakeGenericType(handlerType)));
        services.TryAdd(ServiceDescriptor.Scoped(handlerType, handlerType));
        return services;
    }
}

using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using ACLPlugins.Runtime.Security;
using ACLPlugins.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Services.Shell;

/// <summary>为 Blazor 组件的 [Inject] 属性按需注入当前插件服务。</summary>
public sealed class ShellComponentPropertyActivator : IComponentPropertyActivator
{
    private sealed record InjectableProperty(
        string Name,
        Type PropertyType,
        object? ServiceKey,
        Action<IComponent, object?> Setter);

    private static readonly Action<IServiceProvider, IComponent> NoOp = static (_, _) => { };
    private readonly ConditionalWeakTable<Type, Action<IServiceProvider, IComponent>> _cache = new();

    public Action<IServiceProvider, IComponent> GetActivator(Type componentType)
    {
        ArgumentNullException.ThrowIfNull(componentType);
        return _cache.GetValue(componentType, BuildActivator);
    }

    private static Action<IServiceProvider, IComponent> BuildActivator(Type componentType)
    {
        var props = CollectInjectableProperties(componentType);
        if (props.Count == 0)
            return NoOp;

        var typeName = componentType.FullName ?? componentType.Name;
        var entries = props.ToArray();
        var wrapProvider = !IsFrameworkAssembly(componentType.Assembly);

        return (serviceProvider, component) =>
        {
            var holder = serviceProvider.GetService<IShellHost>() != null
                ? serviceProvider.GetService<ShellScopeHolder>()
                : null;
            foreach (var entry in entries)
            {
                var value = entry.ServiceKey != null
                    ? ResolveKeyed(serviceProvider, holder, entry, typeName)
                    : ResolveUnkeyed(serviceProvider, holder, entry, typeName, wrapProvider);
                entry.Setter(component, value);
            }
        };
    }

    private static bool IsFrameworkAssembly(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        return name != null
            && (name.StartsWith("Microsoft.", StringComparison.Ordinal)
                || name.StartsWith("System.", StringComparison.Ordinal));
    }

    private static object ResolveKeyed(
        IServiceProvider hostProvider,
        ShellScopeHolder? holder,
        InjectableProperty entry,
        string componentTypeName)
    {
        if (hostProvider is IKeyedServiceProvider hostKeyed)
        {
            var hostVal = hostKeyed.GetKeyedService(entry.PropertyType, entry.ServiceKey);
            if (hostVal != null)
                return hostVal;
        }
        else if (holder == null)
        {
            throw new InvalidOperationException(
                $"Cannot provide a value for property '{entry.Name}' on type '{componentTypeName}'. The service provider does not implement '{nameof(IKeyedServiceProvider)}'.");
        }

        if (holder != null && holder.TryGetServices(out var shellServices) && shellServices is IKeyedServiceProvider shellKeyed)
        {
            var shellVal = shellKeyed.GetKeyedService(entry.PropertyType, entry.ServiceKey);
            if (shellVal != null)
                return shellVal;
        }

        throw new InvalidOperationException(
            $"Cannot provide a value for property '{entry.Name}' on type '{componentTypeName}'. There is no registered keyed service of type '{entry.PropertyType}' with key '{entry.ServiceKey}'.");
    }

    private sealed class ComponentShellServiceProvider(IServiceProvider hostProvider, ShellScopeHolder holder)
        : IServiceProvider, IKeyedServiceProvider
    {
        public object? GetService(Type serviceType)
            => TryResolveService(hostProvider, holder, serviceType, wrapProvider: true, out var resolved) ? resolved : null;

        public object? GetKeyedService(Type serviceType, object? serviceKey)
        {
            if (hostProvider is IKeyedServiceProvider hostKeyed)
            {
                var val = hostKeyed.GetKeyedService(serviceType, serviceKey);
                if (val != null)
                    return val;
            }

            if (holder.TryGetServices(out var shellServices) && shellServices is IKeyedServiceProvider shellKeyed)
                return shellKeyed.GetKeyedService(serviceType, serviceKey);

            return null;
        }

        public object GetRequiredKeyedService(Type serviceType, object? serviceKey)
            => GetKeyedService(serviceType, serviceKey)
               ?? throw new InvalidOperationException($"No service for type '{serviceType}' and service key '{serviceKey}' has been registered.");
    }

    internal static IServiceProvider CreateComponentServiceProvider(IServiceProvider hostProvider, ShellScopeHolder holder)
        => new ComponentShellServiceProvider(hostProvider, holder);

    private static object ResolveUnkeyed(
        IServiceProvider hostProvider,
        ShellScopeHolder? holder,
        InjectableProperty entry,
        string componentTypeName,
        bool wrapProvider)
    {
        if (TryResolveService(hostProvider, holder, entry.PropertyType, wrapProvider, out var resolved) && resolved != null)
            return resolved;

        throw new InvalidOperationException(
            $"Cannot provide a value for property '{entry.Name}' on type '{componentTypeName}'. There is no registered service of type '{entry.PropertyType}'.");
    }

    private static bool TryResolveService(
        IServiceProvider hostProvider,
        ShellScopeHolder? holder,
        Type serviceType,
        bool wrapProvider,
        out object? resolved)
    {
        if (serviceType == typeof(IServiceProvider))
        {
            resolved = wrapProvider && holder != null ? new ComponentShellServiceProvider(hostProvider, holder) : hostProvider;
            return true;
        }

        var isEnumerable = serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>);
        var hostVal = hostProvider.GetService(serviceType);
        if (hostVal != null && (holder == null || !ShouldPreferShellOverHost(serviceType, hostVal, isEnumerable)))
        {
            resolved = hostVal;
            return true;
        }

        if (holder != null)
        {
            if (!isEnumerable && serviceType.IsInterface && !serviceType.IsGenericTypeDefinition)
            {
                var proxy = ShellServiceForwarding.TryCreateProxyDynamic(serviceType, holder, hostProvider);
                if (proxy != null)
                {
                    resolved = proxy;
                    return true;
                }
            }
            else if (holder.TryGetServices(out var shellServices))
            {
                var shellVal = shellServices.GetService(serviceType);
                if (shellVal != null && (!isEnumerable || shellVal is not Array { Length: 0 }))
                {
                    resolved = shellVal;
                    return true;
                }
            }
        }

        resolved = hostVal;
        return hostVal != null;
    }

    private static bool ShouldPreferShellOverHost(Type serviceType, object hostVal, bool isEnumerable)
        => hostVal is DenyAllCurrentUserService
           || hostVal is EmptyPermissionCatalog
           || serviceType == typeof(ACLPlugins.Abstractions.Routing.IServiceRouter)
           || (isEnumerable && hostVal is Array { Length: 0 });

    private static List<InjectableProperty> CollectInjectableProperties(Type type)
    {
        var result = new List<InjectableProperty>();
        var seenByName = new Dictionary<string, List<PropertyInfo>>(StringComparer.Ordinal);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        for (var current = type; current != null && current != typeof(object); current = current.BaseType)
        {
            foreach (var prop in current.GetProperties(flags))
            {
                if (seenByName.TryGetValue(prop.Name, out var seenList))
                {
                    if (IsInheritedProperty(prop, seenList))
                        continue;
                    seenList.Add(prop);
                }
                else
                {
                    seenByName[prop.Name] = [prop];
                }

                var attr = prop.GetCustomAttribute<InjectAttribute>(inherit: true);
                if (attr == null)
                    continue;

                var setterMethod = ResolveSetter(prop);
                if (setterMethod == null)
                    continue;

                result.Add(new InjectableProperty(
                    prop.Name,
                    prop.PropertyType,
                    attr.Key,
                    CompileSetter(setterMethod.DeclaringType ?? current, prop, setterMethod)));
            }
        }

        return result;
    }

    private static bool IsInheritedProperty(PropertyInfo candidate, List<PropertyInfo> derivedProps)
    {
        var candidateGet = candidate.GetMethod?.GetBaseDefinition();
        var candidateSet = candidate.SetMethod?.GetBaseDefinition();
        foreach (var derived in derivedProps)
        {
            if (candidateGet != null && derived.GetMethod?.GetBaseDefinition() == candidateGet)
                return true;
            if (candidateSet != null && derived.SetMethod?.GetBaseDefinition() == candidateSet)
                return true;
        }
        return false;
    }

    private static MethodInfo? ResolveSetter(PropertyInfo prop)
    {
        for (PropertyInfo? p = prop;
             p != null;
             p = p.DeclaringType?.BaseType?.GetProperty(p.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            var setter = p.GetSetMethod(nonPublic: true);
            if (setter != null)
                return setter;
        }
        return null;
    }

    private static Action<IComponent, object?> CompileSetter(Type declaringType, PropertyInfo prop, MethodInfo setterMethod)
    {
        var compParam = Expression.Parameter(typeof(IComponent), "c");
        var valParam = Expression.Parameter(typeof(object), "v");
        var castComp = Expression.Convert(compParam, declaringType);
        var castVal = Expression.Convert(valParam, prop.PropertyType);
        var call = Expression.Call(castComp, setterMethod, castVal);
        return Expression.Lambda<Action<IComponent, object?>>(call, compParam, valParam).Compile();
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;

namespace ACLPlugins.Commands;

/// <summary>
/// 命令处理器元数据查询（网关 / Host UI 桥接共用）。
/// </summary>
public static class CommandHandlerMetadata
{
    public static Type? ResolveHandlerType(IEnumerable<ICommandHandlerDescriptor> descriptors, string commandName)
        => ResolveHandlerType(descriptors, commandName, onNameConflict: null);

    /// <summary>
    /// 按当前登记项解析处理器。同名时后者覆盖前者，与 Shell 登记盖过 Host 的顺序一致。
    /// 类型身份跟着插件加载上下文走，调用方每次调度都要重新解析，不能缓存。
    /// </summary>
    public static Type? ResolveHandlerType(
        IEnumerable<ICommandHandlerDescriptor> descriptors,
        string commandName,
        Action<string, Type, Type>? onNameConflict)
    {
        if (string.IsNullOrWhiteSpace(commandName))
        {
            return null;
        }

        var map = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        foreach (var descriptor in descriptors)
        {
            IndexHandler(map, descriptor.HandlerType, onNameConflict);
        }

        return map.TryGetValue(commandName.Trim(), out var handlerType) ? handlerType : null;
    }

    public static bool RequiresBlazorCircuit(Type? handlerType) =>
        handlerType?.GetCustomAttribute<CommandAttribute>()?.RequiresBlazorCircuit == true;

    public static bool RequiresBlazorCircuit(IEnumerable<ICommandHandlerDescriptor> descriptors, string commandName)
    {
        var handlerType = ResolveHandlerType(descriptors, commandName);
        return RequiresBlazorCircuit(handlerType);
    }

    private static void IndexHandler(Dictionary<string, Type> map, Type type, Action<string, Type, Type>? onNameConflict)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(type.FullName))
        {
            names.Add(type.FullName);
        }

        var attr = type.GetCustomAttribute<CommandAttribute>();
        if (!string.IsNullOrWhiteSpace(attr?.Name))
        {
            names.Add(attr.Name.Trim());
        }

        var derivedName = GetCommandName(type);
        if (!string.IsNullOrWhiteSpace(derivedName))
        {
            names.Add(derivedName);
        }

        if (attr?.Aliases != null)
        {
            foreach (var alias in attr.Aliases)
            {
                if (!string.IsNullOrWhiteSpace(alias))
                {
                    names.Add(alias.Trim());
                }
            }
        }

        foreach (var name in names)
        {
            if (map.TryGetValue(name, out var existing) && existing != type)
            {
                onNameConflict?.Invoke(name, existing, type);
            }

            map[name] = type;
        }
    }

    private static string GetCommandName(Type handlerType)
    {
        var name = handlerType.Name;
        if (name.EndsWith("CommandHandler", StringComparison.Ordinal))
        {
            name = name[..^"CommandHandler".Length];
        }
        else if (name.EndsWith("Handler", StringComparison.Ordinal))
        {
            name = name[..^"Handler".Length];
        }
        else if (name.EndsWith("Command", StringComparison.Ordinal))
        {
            name = name[..^"Command".Length];
        }

        return name;
    }
}

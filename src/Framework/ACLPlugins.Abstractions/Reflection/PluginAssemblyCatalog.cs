using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Loader;

namespace ACLPlugins.Abstractions.Reflection;

/// <summary>
/// 活动插件程序集目录（Host Default ALC + <see cref="ReplaceActiveContexts"/> 登记的插件 ALC）。
/// 不扫描进程内全部 ALC：旧上下文 Unload 后仍可能短暂残留，扫全量会导致同名类型双份身份。
/// </summary>
public static class PluginAssemblyCatalog
{
    private static readonly object Gate = new();
    private static AssemblyLoadContext[] _activeContexts = Array.Empty<AssemblyLoadContext>();
    private static Assembly[]? _assemblies;
    private static Type[]? _types;
    private static long _generationVersion;

    public static long GenerationVersion => Interlocked.Read(ref _generationVersion);

    public static bool IsCandidateAssembly(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        if (string.IsNullOrEmpty(name) || assembly.IsDynamic)
        {
            return false;
        }

        if (name.StartsWith("ACLPlugins.", StringComparison.Ordinal)
            || name.Equals("ACL.SharedEntities", StringComparison.Ordinal)
            || name.StartsWith("ACL.", StringComparison.Ordinal))
        {
            return true;
        }

        try
        {
            return assembly.IsDefined(typeof(ManifestAttribute), inherit: false);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>用当前 Shell 的插件 ALC 整表替换活动集；未列入的上下文不参与反射。</summary>
    public static void ReplaceActiveContexts(IEnumerable<AssemblyLoadContext>? contexts)
    {
        var snapshot = (contexts ?? Enumerable.Empty<AssemblyLoadContext>())
            .Where(static context => context != null && context != AssemblyLoadContext.Default)
            .Distinct()
            .ToArray();

        lock (Gate)
        {
            _activeContexts = snapshot;
            _assemblies = null;
            _types = null;
            Interlocked.Increment(ref _generationVersion);
        }

        // 插件重载：以插件类型为键/值的静态缓存全部作废，避免旧插件 ALC 被框架缓存持有
        PluginTypeCaches.ResetAll();
    }

    /// <summary>判断类型所属的插件上下文是否仍在使用。</summary>
    public static bool IsActiveContext(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var alc = AssemblyLoadContext.GetLoadContext(type.Assembly);
        if (alc == null || alc == AssemblyLoadContext.Default || !alc.IsCollectible)
            return true;

        AssemblyLoadContext[] snapshot;
        lock (Gate)
        {
            snapshot = _activeContexts;
        }
        return Array.IndexOf(snapshot, alc) >= 0;
    }

    private static class CollectibleTypeAnchor<T>
    {
        public static readonly ConcurrentBag<object> Items = new();
    }

    /// <summary>找出类型里的可回收插件类型。</summary>
    public static Type? FindCollectibleType(Type? type)
    {
        if (type == null) return null;
        if (type.IsByRef || type.IsPointer || type.IsArray)
            return FindCollectibleType(type.GetElementType());
        if (type.Assembly.IsCollectible && !type.ContainsGenericParameters)
            return type;
        if (type.IsGenericType)
        {
            foreach (var arg in type.GetGenericArguments())
            {
                var found = FindCollectibleType(arg);
                if (found != null) return found;
            }
        }
        return null;
    }

    /// <summary>把缓存对象挂到插件类型自己的泛型静态字段上，随插件程序集一起回收。</summary>
    public static void AnchorToCollectibleType(Type collectibleType, object value)
    {
        ArgumentNullException.ThrowIfNull(collectibleType);
        ArgumentNullException.ThrowIfNull(value);
        if (!collectibleType.Assembly.IsCollectible)
            return;

        var anchorType = ResolveValidGenericArgument(collectibleType);
        if (anchorType == null)
            return;

        var bag = (ConcurrentBag<object>)typeof(CollectibleTypeAnchor<>)
            .MakeGenericType(anchorType)
            .GetField(nameof(CollectibleTypeAnchor<object>.Items))!
            .GetValue(null)!;
        bag.Add(value);
    }

    private static Type? ResolveValidGenericArgument(Type type)
    {
        if (!type.IsByRef && !type.IsPointer && !type.ContainsGenericParameters && !type.IsByRefLike && !(type.IsAbstract && type.IsSealed))
            return type;

        foreach (var candidate in type.Assembly.GetTypes())
        {
            if (!candidate.ContainsGenericParameters && !candidate.IsByRefLike && !(candidate.IsAbstract && candidate.IsSealed))
                return candidate;
        }
        return null;
    }

    public static IReadOnlyList<Assembly> EnumerateAssemblies()
    {
        EnsureIndex();
        return _assemblies!;
    }

    public static IReadOnlyList<Type> EnumerateTypes()
    {
        EnsureIndex();
        return _types!;
    }

    public static void Invalidate()
    {
        lock (Gate)
        {
            _assemblies = null;
            _types = null;
        }
    }

    private static void EnsureIndex()
    {
        if (_assemblies != null && _types != null)
        {
            return;
        }

        lock (Gate)
        {
            if (_assemblies != null && _types != null)
            {
                return;
            }

            var assemblies = SnapshotAssemblies(_activeContexts);

            var types = new List<Type>(capacity: 1024);
            foreach (var assembly in assemblies)
            {
                Type[] loaded;
                try
                {
                    loaded = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    loaded = ex.Types.Where(static t => t != null).Cast<Type>().ToArray();
                }
                catch
                {
                    continue;
                }

                types.AddRange(loaded);
            }

            _assemblies = assemblies;
            _types = types.ToArray();
        }
    }

    private static Assembly[] SnapshotAssemblies(AssemblyLoadContext[] activeContexts)
    {
        var result = new List<Assembly>();
        var hostNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var assembly in AssemblyLoadContext.Default.Assemblies)
        {
            if (!IsCandidateAssembly(assembly)) continue;
            hostNames.Add(assembly.GetName().Name!);
            result.Add(assembly);
        }

        var seen = new HashSet<Assembly>(result);
        foreach (var context in activeContexts)
        {
            foreach (var assembly in context.Assemblies)
            {
                if (!IsCandidateAssembly(assembly)) continue;
                // 与 Host 同名的框架程序集以 Default ALC 为准。
                if (hostNames.Contains(assembly.GetName().Name!)) continue;
                if (seen.Add(assembly)) result.Add(assembly);
            }
        }

        return result.ToArray();
    }
}

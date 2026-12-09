using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace ACLPlugins.Abstractions.Reflection;

/// <summary>
/// 以插件类型（Type、成员、委托、枚举值等）为键或值的进程级静态缓存。
/// 随插件重载生命周期重置：<see cref="PluginAssemblyCatalog.ReplaceActiveContexts"/> 重载插件时全部清空，
/// 不再持有旧插件 ALC 的类型，旧插件卸载后可以被回收；新加载的插件按需重新填充。
/// 框架里所有这类静态缓存都用它，而不是裸的 <see cref="ConcurrentDictionary{TKey, TValue}"/>。
/// </summary>
public sealed class PluginTypeCache<TKey, TValue> : ConcurrentDictionary<TKey, TValue>, PluginTypeCaches.IResettable
    where TKey : notnull
{
    public PluginTypeCache() => PluginTypeCaches.Register(this);

    public PluginTypeCache(IEqualityComparer<TKey> comparer) : base(comparer) => PluginTypeCaches.Register(this);

    void PluginTypeCaches.IResettable.Reset() => Clear();
}

/// <summary>所有 <see cref="PluginTypeCache{TKey, TValue}"/> 的登记处（弱引用：缓存本身定义在插件里时不因登记而被钉住）。</summary>
public static class PluginTypeCaches
{
    public interface IResettable
    {
        void Reset();
    }

    private static readonly object Gate = new();
    private static readonly List<WeakReference<IResettable>> Caches = new();

    public static void Register(IResettable cache)
    {
        lock (Gate)
        {
            Caches.RemoveAll(static w => !w.TryGetTarget(out _));
            Caches.Add(new WeakReference<IResettable>(cache));
        }
    }

    /// <summary>插件重载时清空全部插件类型缓存。</summary>
    public static void ResetAll()
    {
        IResettable[] live;
        lock (Gate)
        {
            Caches.RemoveAll(static w => !w.TryGetTarget(out _));
            live = new IResettable[Caches.Count];
            var i = 0;
            foreach (var w in Caches)
                if (w.TryGetTarget(out var c)) live[i++] = c;
            Array.Resize(ref live, i);
        }
        foreach (var cache in live) cache.Reset();
    }
}

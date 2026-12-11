using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace ACLPlugins.Abstractions.Reflection;

/// <summary>按插件类型索引的缓存，插件卸载时自动回收。</summary>
public sealed class PluginTypeCache<TKey, TValue> : PluginTypeCaches.IResettable
    where TKey : notnull
{
    private readonly IEqualityComparer<TKey>? _comparer;
    private readonly ConditionalWeakTable<Type, ConcurrentDictionary<TKey, TValue>> _byType = new();
    private readonly ConcurrentDictionary<TKey, TValue> _fallback;

    public PluginTypeCache()
    {
        _fallback = new ConcurrentDictionary<TKey, TValue>();
        PluginTypeCaches.Register(this);
    }

    public PluginTypeCache(IEqualityComparer<TKey> comparer)
    {
        _comparer = comparer;
        _fallback = new ConcurrentDictionary<TKey, TValue>(comparer);
        PluginTypeCaches.Register(this);
    }

    public TValue this[TKey key]
    {
        get => BucketFor(key)[key];
        set => BucketFor(key)[key] = value;
    }

    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
        => BucketFor(key).TryGetValue(key, out value);

    public bool TryAdd(TKey key, TValue value)
        => BucketFor(key).TryAdd(key, value);

    public bool TryRemove(TKey key, [MaybeNullWhen(false)] out TValue value)
        => BucketFor(key).TryRemove(key, out value);

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> valueFactory)
        => BucketFor(key).GetOrAdd(key, valueFactory);

    public TValue GetOrAdd<TArg>(TKey key, Func<TKey, TArg, TValue> valueFactory, TArg factoryArgument)
        => BucketFor(key).GetOrAdd(key, valueFactory, factoryArgument);

    public TValue GetOrAdd(TKey key, TValue value)
        => BucketFor(key).GetOrAdd(key, value);

    public void Clear()
    {
        _byType.Clear();
        _fallback.Clear();
    }

    void PluginTypeCaches.IResettable.Reset() => Clear();

    private ConcurrentDictionary<TKey, TValue> BucketFor(TKey key)
    {
        var owner = ExtractOwnerType(key);
        if (owner == null)
            return _fallback;

        var table = _byType;
        return table.GetValue(owner, _ => _comparer != null
            ? new ConcurrentDictionary<TKey, TValue>(_comparer)
            : new ConcurrentDictionary<TKey, TValue>());
    }

    private static Type? ExtractOwnerType(TKey key)
    {
        if (key is Type t)
            return t;
        if (key is Enum e)
            return e.GetType();
        if (key is ITuple { Length: > 0 } tuple && tuple[0] is Type tupleType)
            return tupleType;
        return null;
    }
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

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.Core.PageConfig
{
    /// <summary>
    /// 全局页面业务配置元数据注册中心，汇总各插件 PageView 声明的配置项。
    /// 维护实体类型 → PageCode 映射，供发号与 PageCodeResolver 使用。
    /// 热更新重载插件时，新插件实例已经在接请求而 PageView 还没预热完：这段时间先查新快照已建出的声明，
    /// 没有再退回旧快照的声明，预热完成后旧快照整份丢弃。
    /// </summary>
    public static class PageConfigRegistry
    {
        private sealed class Snapshot
        {
            public readonly ConcurrentDictionary<string, List<PageConfigDefinition>> Pages = new(StringComparer.OrdinalIgnoreCase);
            public readonly ConcurrentDictionary<Type, string> EntityToPageCode = new();
            public readonly ConcurrentDictionary<string, ConcurrentDictionary<string, string>> Permissions = new(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly object _gate = new();
        private static volatile Snapshot _current = new();
        private static volatile Snapshot? _previous;

        public static void Register(PageConfigOptions options) => Register(null, options);

        /// <summary>
        /// 注册配置，并记录实体 → pageCode（由 UsePageConfig&lt;TEntity&gt; 调用）。
        /// </summary>
        public static void Register(Type? entityType, PageConfigOptions options)
        {
            if (options == null || string.IsNullOrWhiteSpace(options.PageCode)) return;

            var target = _current;
            var list = target.Pages.GetOrAdd(options.PageCode, _ => new List<PageConfigDefinition>());
            lock (list)
            {
                foreach (var def in options.Definitions)
                {
                    def.PageCode = options.PageCode;
                    var idx = list.FindIndex(d =>
                        string.Equals(d.ConfigKey, def.ConfigKey, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) list[idx] = def;
                    else list.Add(def);
                }
            }

            if (entityType != null)
                target.EntityToPageCode[entityType] = options.PageCode;
        }

        public static string? GetPageCodeByType(Type entityType)
        {
            if (_current.EntityToPageCode.TryGetValue(entityType, out var code)) return code;
            var previous = _previous;
            return previous != null && previous.EntityToPageCode.TryGetValue(entityType, out code) ? code : null;
        }

        /// <summary>pageCode 是否由某个 PageView 注册过（当前或上一代快照）。页面配置服务据此拒绝未注册的页面。</summary>
        public static bool IsRegistered(string? pageCode)
        {
            if (string.IsNullOrWhiteSpace(pageCode)) return false;
            if (_current.Pages.ContainsKey(pageCode)) return true;
            var previous = _previous;
            return previous != null && previous.Pages.ContainsKey(pageCode);
        }

        public static IReadOnlyList<PageConfigDefinition> GetDefinitions(string pageCode)
        {
            if (string.IsNullOrWhiteSpace(pageCode)) return Array.Empty<PageConfigDefinition>();
            if (!_current.Pages.TryGetValue(pageCode, out var list))
            {
                var previous = _previous;
                if (previous == null || !previous.Pages.TryGetValue(pageCode, out list))
                    return Array.Empty<PageConfigDefinition>();
            }
            lock (list) { return list.ToList(); }
        }

        /// <summary>当前代已声明的配置项；这一代还没有的页面退回上一代。</summary>
        public static IReadOnlyList<PageConfigDefinition> EnumerateDefinitions()
        {
            var map = new Dictionary<string, List<PageConfigDefinition>>(StringComparer.OrdinalIgnoreCase);
            TakePages(_current, map);
            var previous = _previous;
            if (previous != null) TakePages(previous, map);
            return map.SelectMany(pair => pair.Value).ToList();
        }

        /// <summary>把页面配置按钮的权限码记在 PageCode + ViewCode 上，供抽屉命令按页面鉴权。</summary>
        public static void BindPermission(string pageCode, string viewCode, string permissionCode)
        {
            if (string.IsNullOrWhiteSpace(pageCode) || string.IsNullOrWhiteSpace(viewCode) || string.IsNullOrWhiteSpace(permissionCode))
                return;
            var map = _current.Permissions.GetOrAdd(pageCode, _ => new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            map[viewCode] = permissionCode;
        }

        /// <summary>
        /// 取出该页的页面设置权限。指定了 ViewCode 就只认这一页；没指定且该 PageCode 只有一条绑定时用那一条。
        /// </summary>
        public static string? ResolvePermission(string? pageCode, string? viewCode)
        {
            if (string.IsNullOrWhiteSpace(pageCode)) return null;
            var map = FindPermissions(_current, pageCode) ?? FindPermissions(_previous, pageCode);
            if (map == null) return null;
            if (!string.IsNullOrWhiteSpace(viewCode))
                return map.TryGetValue(viewCode, out var code) ? code : null;
            return map.Count == 1 ? map.Values.First() : null;
        }

        private static void TakePages(Snapshot snapshot, Dictionary<string, List<PageConfigDefinition>> map)
        {
            foreach (var pair in snapshot.Pages)
            {
                if (map.ContainsKey(pair.Key)) continue;
                lock (pair.Value) map[pair.Key] = pair.Value.ToList();
            }
        }

        private static ConcurrentDictionary<string, string>? FindPermissions(Snapshot? snapshot, string pageCode)
        {
            if (snapshot == null || !snapshot.Permissions.TryGetValue(pageCode, out var map) || map.IsEmpty)
                return null;
            return map;
        }

        /// <summary>新一代 Shell 提交时调用：之后的注册进新一代，上一代的声明保留到 <see cref="CompleteGeneration"/>。</summary>
        public static void BeginGeneration()
        {
            lock (_gate)
            {
                _previous ??= _current;
                _current = new Snapshot();
            }
        }

        /// <summary>新一代 PageView 预热完成后调用：丢弃上一代的声明。</summary>
        public static void CompleteGeneration()
        {
            lock (_gate) _previous = null;
        }

        public static void Clear()
        {
            lock (_gate)
            {
                _current = new Snapshot();
                _previous = null;
            }
        }
    }
}

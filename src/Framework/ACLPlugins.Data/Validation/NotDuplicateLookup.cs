using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using SqlSugar;

namespace ACLPlugins.Data.Validation
{
    /// <summary>
    /// 导入场景的批量排重：先按导入键 <c>IN</c> 查出已有值，行校验走内存，避免逐行 EXISTS。
    /// </summary>
    internal static class NotDuplicateLookup
    {
        private static readonly AsyncLocal<Cache?> Ambient = new();

        internal sealed class Cache
        {
            public Dictionary<string, HashSet<string>> ExistingKeys { get; } = new(StringComparer.Ordinal);

            public bool Contains(Type entityType, IManagedProperty[] properties, object?[] values)
            {
                if (!ExistingKeys.TryGetValue(MakeRuleKey(entityType, properties), out var set))
                    return false;
                return set.Contains(MakeValueKey(values));
            }
        }

        internal static IReadOnlyList<NotDuplicateRule> ResolveRules<T>(PageView<T>? pageView)
            where T : ManagedEntity
        {
            var all = pageView != null
                ? pageView.RuleSet.Rules
                : EntityRuleFactory.GetAttributeRuleSet(typeof(T)).Rules;
            var list = new List<NotDuplicateRule>();
            foreach (var rule in all)
            {
                if (rule is NotDuplicateRule nd)
                    list.Add(nd);
            }
            return list;
        }

        internal static IDisposable Use(Cache cache)
        {
            var previous = Ambient.Value;
            Ambient.Value = cache;
            return new RestoreCache(previous);
        }

        /// <summary>
        /// 若当前处于导入批量探测作用域，用内存集合判断是否已存在；否则返回 false 让规则走单条查询。
        /// </summary>
        internal static bool TryResolve(Type entityType, IManagedProperty[] properties, object?[] values, out bool exists)
        {
            var cache = Ambient.Value;
            if (cache == null)
            {
                exists = false;
                return false;
            }

            exists = cache.Contains(entityType, properties, values);
            return true;
        }

        internal static Cache Prefetch<T>(ISqlSugarClient rootDb, IReadOnlyList<NotDuplicateRule> rules, IReadOnlyList<T> entities)
            where T : class, new()
        {
            var db = SqlSugarDbRouter.Resolve(rootDb, typeof(T));
            var cache = new Cache();
            foreach (var rule in rules)
            {
                var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (entities.Count > 0)
                {
                    if (rule.Properties.Length == 1)
                        PrefetchSingle(db, rule.Properties[0].Name, entities, existing);
                    else
                        PrefetchComposite(db, rule.Properties, entities, existing);
                }

                cache.ExistingKeys[MakeRuleKey(typeof(T), rule.Properties)] = existing;
            }

            return cache;
        }

        private static void PrefetchSingle<T>(ISqlSugarClient db, string propName, IReadOnlyList<T> entities, HashSet<string> existing)
            where T : class, new()
        {
            var pi = typeof(T).GetProperty(propName, BindingFlags.Public | BindingFlags.Instance);
            if (pi == null) return;

            var candidates = DistinctValues(entities, e => pi.GetValue(e));
            if (candidates.Count == 0) return;

            var col = Dialects.SqlDialectFactory.Column(db, typeof(T), propName);
            foreach (var batch in SqlInList.Split(db, candidates, "v"))
            {
                var hits = ACLPlugins.Security.OrgScopeQueries.TakenValues<T>(db, new[] { col }, $"{col} IN ({batch.Placeholders})",
                    batch.Parameters.ToArray(), EntityDeleteBehavior.UsesSoftDelete(typeof(T)));
                foreach (var hit in hits)
                {
                    var key = NormalizeKey(hit[0]?.ToString());
                    if (key != null)
                        existing.Add(key);
                }
            }
        }

        private static void PrefetchComposite<T>(
            ISqlSugarClient db,
            IManagedProperty[] properties,
            IReadOnlyList<T> entities,
            HashSet<string> existing)
            where T : class, new()
        {
            var propInfos = new PropertyInfo[properties.Length];
            for (int p = 0; p < properties.Length; p++)
            {
                var pi = typeof(T).GetProperty(properties[p].Name, BindingFlags.Public | BindingFlags.Instance);
                if (pi == null) return;
                propInfos[p] = pi;
            }

            var candidates = new List<object?[]>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entity in entities)
            {
                var values = new object?[propInfos.Length];
                bool empty = false;
                for (int p = 0; p < propInfos.Length; p++)
                {
                    values[p] = propInfos[p].GetValue(entity);
                    if (IsEmpty(values[p]))
                    {
                        empty = true;
                        break;
                    }
                }

                if (empty) continue;
                if (seen.Add(MakeValueKey(values)))
                    candidates.Add(values);
            }

            if (candidates.Count == 0) return;

            var quotedCols = Array.ConvertAll(properties, p => Dialects.SqlDialectFactory.Column(db, typeof(T), p.Name));
            int orChunk = Math.Max(1, SqlInList.MaxItems / Math.Max(1, properties.Length));
            for (int i = 0; i < candidates.Count; i += orChunk)
            {
                int take = Math.Min(orChunk, candidates.Count - i);
                var whereClauses = new List<string>(take);
                var sugarParams = new List<SugarParameter>(take * properties.Length);

                for (int j = 0; j < take; j++)
                {
                    var values = candidates[i + j];
                    var parts = new List<string>(properties.Length);
                    for (int p = 0; p < properties.Length; p++)
                    {
                        var paramName = $"c{j}_{p}";
                        parts.Add($"{quotedCols[p]} = @{paramName}");
                        sugarParams.Add(CreateParameter(paramName, values[p]));
                    }

                    whereClauses.Add("(" + string.Join(" AND ", parts) + ")");
                }

                var hits = ACLPlugins.Security.OrgScopeQueries.TakenValues<T>(db, quotedCols,
                    string.Join(" OR ", whereClauses), sugarParams.ToArray(), EntityDeleteBehavior.UsesSoftDelete(typeof(T)));
                foreach (var hit in hits)
                {
                    var values = new object?[propInfos.Length];
                    for (int p = 0; p < propInfos.Length; p++)
                        values[p] = ConvertTo(hit[p], propInfos[p].PropertyType);
                    existing.Add(MakeValueKey(values));
                }
            }
        }

        private static List<object> DistinctValues<T>(IReadOnlyList<T> entities, Func<T, object?> getter)
        {
            var list = new List<object>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entity in entities)
            {
                var raw = getter(entity);
                var key = NormalizeKey(raw);
                if (key == null) continue;
                if (!seen.Add(key)) continue;
                list.Add(raw is string s ? s.Trim() : raw!);
            }

            return list;
        }

        internal static string MakeRuleKey(Type entityType, IManagedProperty[] properties)
            => entityType.FullName + ":" + string.Join(",", Array.ConvertAll(properties, p => p.Name));

        internal static string MakeValueKey(object?[] values)
        {
            var parts = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
                parts[i] = values[i]?.ToString()?.Trim() ?? "";
            return string.Join('\u001f', parts);
        }

        internal static string? NormalizeKey(object? value)
        {
            if (IsEmpty(value)) return null;
            return value is string s ? s.Trim() : value!.ToString();
        }

        internal static bool IsEmpty(object? value)
            => value == null || (value is string s && string.IsNullOrWhiteSpace(s));

        internal static SugarParameter CreateParameter(string name, object? value)
            => SqlParameters.Create("@" + name, value);

        private sealed class RestoreCache : IDisposable
        {
            private readonly Cache? _previous;
            private bool _disposed;

            public RestoreCache(Cache? previous) => _previous = previous;

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                Ambient.Value = _previous;
            }
        }

        /// <summary>库里读回的键值转回属性类型，和内存里的实体值用同一个键。</summary>
        private static object? ConvertTo(object? value, Type type)
        {
            if (value == null) return null;
            var target = Nullable.GetUnderlyingType(type) ?? type;
            if (target.IsInstanceOfType(value)) return value;
            if (target.IsEnum) return Enum.ToObject(target, value);
            if (target == typeof(Guid)) return Guid.Parse(value.ToString()!);
            return Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}

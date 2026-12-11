using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Reflection;
using ACLPlugins.Core.Localization;

namespace ACLPlugins.UI.Definition.ClientMetaModel
{
    /// <summary>
    /// 由 ViewCode（优先）或实体名定位 <see cref="PageViewConfig{TModel}"/> 及其构建后的界面元数据。
    /// </summary>
    public static class PageViewLocator
    {
        private static readonly ConcurrentDictionary<string, Type?> _typeCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, EntityViewMeta> _metaCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, Type> _explicitViewCodeTypes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<ViewRouteKeyMeta> _routes = new();
        private static readonly object _indexLock = new();
        private static bool _indexed;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, string> _viewCodeTypeCache = new();

        /// <summary>
        /// 解析指定视图类的 ViewCode（若无显式 ViewCode 则回退到实体名）。
        /// </summary>
        public static string ResolveViewCode<TView>() where TView : class, new()
        {
            return _viewCodeTypeCache.GetValue(typeof(TView), t =>
            {
                var meta = BuildMeta(new TView());
                if (meta == null)
                    throw new InvalidOperationException($"无法构建视图 {t.Name} 的元数据。");
                return string.IsNullOrWhiteSpace(meta.ViewCode) ? meta.EntityName : meta.ViewCode;
            });
        }

        public static Func<IServiceProvider?>? ServiceProviderAccessor { get; set; }

        public static Type? FindConfigType(string entityName)
        {
            if (string.IsNullOrWhiteSpace(entityName)) return null;

            EnsureIndexed();
            if (_explicitViewCodeTypes.TryGetValue(entityName, out var byCode))
                return byCode;

            if (_typeCache.TryGetValue(entityName, out var cached)) return cached;

            var resolved = FindDefaultTypeByEntityName(entityName);
            if (resolved != null) _typeCache[entityName] = resolved;
            return resolved;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, Func<object>> _configFactoryCache = new();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, Func<object, EntityViewMeta?>> _buildMetaInvokers = new();

        public static object? CreateConfig(string entityName)
        {
            var type = FindConfigType(entityName);
            if (type == null) return null;

            var factory = _configFactoryCache.GetValue(type, t =>
            {
                var newExpr = System.Linq.Expressions.Expression.New(t);
                return System.Linq.Expressions.Expression.Lambda<Func<object>>(newExpr).Compile();
            });

            return factory();
        }

        public static EntityViewMeta? GetMeta(string entityName)
            => GetMeta(entityName, CultureInfo.CurrentUICulture.Name);

        public static EntityViewMeta? GetMeta(string entityName, string? culture)
        {
            if (string.IsNullOrWhiteSpace(entityName)) return null;

            var normalizedCulture = string.IsNullOrWhiteSpace(culture) ? UiText.DefaultCulture : culture.Trim();
            var cacheKey = $"{entityName}|{normalizedCulture}";
            if (_metaCache.TryGetValue(cacheKey, out var cached)) return cached;

            var instance = CreateConfig(entityName);
            if (instance == null) return null;

            if (ServiceProviderAccessor?.Invoke() is { } sp && instance is IPageViewServiceAware aware)
                aware.AttachServices(sp);

            EntityViewMeta? meta;
            using (UiText.UseCulture(normalizedCulture))
            {
                meta = BuildMeta(instance);
                if (meta == null) return null;
                MetaTextLocalizer.Apply(meta, instance.GetType().Assembly);
            }

            if (string.IsNullOrWhiteSpace(meta.ViewCode))
                meta.ViewCode = meta.EntityName;

            _metaCache[cacheKey] = meta;
            if (!string.Equals(entityName, meta.ViewCode, StringComparison.OrdinalIgnoreCase))
                _metaCache[$"{meta.ViewCode}|{normalizedCulture}"] = meta;
            return meta;
        }

        public static EntityViewMeta? Locate(string entityName) => GetMeta(entityName);
        public static EntityViewMeta? Locate(string entityName, string? culture) => GetMeta(entityName, culture);

        public static EntityViewMeta? BuildMeta(object pageViewConfig)
        {
            if (pageViewConfig == null) return null;

            var type = pageViewConfig.GetType();
            var invoker = _buildMetaInvokers.GetValue(type, t =>
            {
                var build = t.GetMethod("Build", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes)
                    ?? t.BaseType?.GetMethod("Build", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);

                if (build == null) return _ => null;

                var pObj = System.Linq.Expressions.Expression.Parameter(typeof(object), "obj");
                var castObj = System.Linq.Expressions.Expression.Convert(pObj, t);
                var call = System.Linq.Expressions.Expression.Call(castObj, build);
                var castResult = System.Linq.Expressions.Expression.Convert(call, typeof(EntityViewMeta));

                return System.Linq.Expressions.Expression.Lambda<Func<object, EntityViewMeta?>>(castResult, pObj).Compile();
            });

            return invoker(pageViewConfig);
        }

        public static EntityPropertyMeta? FindProperty(EntityViewMeta? meta, string propertyName)
        {
            if (meta == null || string.IsNullOrWhiteSpace(propertyName)) return null;

            var lists = new[]
            {
                meta.DetailProperties,
                meta.QueryProperties,
                meta.ListProperties,
                meta.Properties
            };

            foreach (var list in lists)
            {
                var found = list?.FirstOrDefault(p =>
                    string.Equals(p.PropertyName, propertyName, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
            }

            return null;
        }

        public static ViewRouteKeyMeta ResolveRoute(string scope, int key)
        {
            EnsureIndexed();
            var route = _routes.FirstOrDefault(r =>
                string.Equals(r.Scope, scope, StringComparison.OrdinalIgnoreCase) && r.Key == key);
            if (route == null)
                throw new InvalidOperationException($"未登记的路由 ({scope}, {key})。");
            return route;
        }

        public static string BuildDirectUrl(string viewCode, object id, object? extras = null)
        {
            if (string.IsNullOrWhiteSpace(viewCode))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("viewCode 不能为空。");
            if (id == null || IsEmptyId(id))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("id 不能为空。");

            var query = new List<string> { "id=" + Uri.EscapeDataString(Convert.ToString(id, CultureInfo.InvariantCulture) ?? "") };
            AppendExtras(query, extras);
            return $"/view/{viewCode.Trim()}?{string.Join("&", query)}";
        }

        public static string BuildOpenUrl(string scope, int key, object row, object? extras = null)
        {
            var route = ResolveRoute(scope, key);
            var id = ReadSourceValue(row, route.IdProperty);
            if (id == null || IsEmptyId(id))
                throw new InvalidOperationException($"路由 ({scope}, {key}) 的来源行没有 {route.IdProperty}。");

            var query = new List<string> { "id=" + Uri.EscapeDataString(Convert.ToString(id, CultureInfo.InvariantCulture) ?? "") };
            foreach (var pass in route.Pass)
            {
                var val = ReadSourceValue(row, pass);
                if (val == null || IsEmptyId(val) && string.Equals(val?.ToString(), "0", StringComparison.Ordinal))
                {
                    if (val == null) continue;
                }
                query.Add(ToQueryKey(pass) + "=" + Uri.EscapeDataString(Convert.ToString(val, CultureInfo.InvariantCulture) ?? ""));
            }

            AppendExtras(query, extras);
            return $"/view/{route.ViewCode}?{string.Join("&", query)}";
        }

        public static void ClearCache()
        {
            _typeCache.Clear();
            _metaCache.Clear();
            _explicitViewCodeTypes.Clear();
            _viewCodeTypeCache.Clear();
            _configFactoryCache.Clear();
            _buildMetaInvokers.Clear();
            lock (_indexLock)
            {
                _routes.Clear();
                _indexed = false;
            }
        }

        private static readonly HashSet<string> ConfigBaseNames = new(StringComparer.Ordinal)
        {
            "ACLPlugins.UI.Definition.ClientMetaModel.PageViewConfig`1",
            "ACLPlugins.UI.Definition.ClientMetaModel.WebViewConfig`1"
        };

        /// <summary>
        /// 预热全系统 PageView：触发各 PageView 的 OnGlobal()，填满 PageConfigRegistry。
        /// 必须在 PluginAssemblyCatalog.ReplaceActiveContexts 和 ServiceProviderAccessor 赋值之后调用。
        /// </summary>
        public static void WarmAll() => EnsureIndexed();

        private static void EnsureIndexed()
        {
            if (_indexed) return;
            lock (_indexLock)
            {
                if (_indexed) return;
                _explicitViewCodeTypes.Clear();
                _routes.Clear();

                foreach (var type in PluginAssemblyCatalog.EnumerateTypes())
                {
                    if (type.IsAbstract || type.IsGenericTypeDefinition) continue;
                    if (GetModelType(type) == null) continue;
                    if (type.GetConstructor(Type.EmptyTypes) == null) continue;

                    object instance;
                    try { instance = Activator.CreateInstance(type)!; }
                    catch (Exception ex)
                    {
                        Serilog.Log.Warning(ex, "[PageViewLocator] 实例化 PageView 失败，已跳过: {Type}", type.FullName);
                        continue;
                    }

                    EntityViewMeta? meta;
                    try { meta = BuildMeta(instance); }
                    catch (Exception ex)
                    {
                        Serilog.Log.Warning(ex, "[PageViewLocator] 构建 PageView 元数据失败，已跳过: {Type}", type.FullName);
                        continue;
                    }
                    if (meta == null) continue;

                    if (string.IsNullOrWhiteSpace(meta.ViewCode))
                        meta.ViewCode = meta.EntityName;

                    if (meta.ViewCodeIsExplicit)
                    {
                        if (_explicitViewCodeTypes.TryGetValue(meta.ViewCode, out var existing)
                            && existing != type)
                        {
                            throw new InvalidOperationException(
                                $"ViewCode '{meta.ViewCode}' 被 {FormatTypeIdentity(existing)} 与 {FormatTypeIdentity(type)} 重复声明。");
                        }
                        _explicitViewCodeTypes[meta.ViewCode] = type;
                    }

                    foreach (var route in meta.RouteKeys)
                    {
                        route.ViewCode = meta.ViewCode;
                        _routes.Add(route);
                    }
                }

                _indexed = true;
            }
        }

        private static string FormatTypeIdentity(Type type) => $"{type.FullName} ({type.Assembly.GetName().Name})";

        private static Type? FindDefaultTypeByEntityName(string entityName)
        {
            var candidates = new List<Type>();
            foreach (var type in PluginAssemblyCatalog.EnumerateTypes())
            {
                if (type.IsAbstract || type.IsGenericTypeDefinition) continue;
                if (GetModelType(type)?.Name.Equals(entityName, StringComparison.OrdinalIgnoreCase) == true)
                    candidates.Add(type);
            }

            // 同实体多 PageView 时：默认列表页优先（未显式 ViewCode），显式备用 View（如送样只读）不得抢实体名入口。
            return candidates
                .OrderByDescending(t => !IsContentViewType(t))
                .ThenByDescending(t => !IsExplicitAlternateView(t, entityName))
                .ThenByDescending(t => t.Name.EndsWith("PageView", StringComparison.Ordinal) || t.Name.EndsWith("ListView", StringComparison.Ordinal) || t.Name.EndsWith("PageViewConfig", StringComparison.Ordinal) || t.Name.EndsWith("Face", StringComparison.Ordinal))
                .ThenBy(t => t.Assembly.GetName().Name, StringComparer.Ordinal)
                .ThenBy(t => t.FullName, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        /// <summary>
        /// 显式 ViewCode 且不等于实体名 → 备用视图，不能作为 /api/meta/{EntityName}/ui 的默认实现。
        /// </summary>
        private static bool IsExplicitAlternateView(Type type, string entityName)
        {
            try
            {
                var instance = Activator.CreateInstance(type);
                if (instance == null) return false;
                var meta = BuildMeta(instance);
                if (meta == null) return false;
                if (!meta.ViewCodeIsExplicit) return false;
                var code = string.IsNullOrWhiteSpace(meta.ViewCode) ? meta.EntityName : meta.ViewCode;
                return !string.Equals(code, entityName, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsContentViewType(Type type)
        {
            var cur = type;
            while (cur != null && cur != typeof(object))
            {
                if (cur.Name.StartsWith("ContentView", StringComparison.Ordinal))
                    return true;
                cur = cur.BaseType;
            }
            return false;
        }

        private static Type? GetModelType(Type type)
        {
            var current = type.BaseType;
            while (current != null && current != typeof(object))
            {
                if (current.IsGenericType)
                {
                    var definition = current.GetGenericTypeDefinition();
                    if (definition == typeof(PageViewConfig<>) ||
                        (definition.FullName != null && ConfigBaseNames.Contains(definition.FullName)))
                    {
                        return current.GetGenericArguments()[0];
                    }
                }
                current = current.BaseType;
            }
            return null;
        }

        public static object? ReadSourceValue(object row, string propertyName)
        {
            if (row == null || string.IsNullOrWhiteSpace(propertyName)) return null;

            if (row is JsonElement je)
            {
                if (je.ValueKind != JsonValueKind.Object) return null;
                foreach (var p in je.EnumerateObject())
                {
                    if (string.Equals(p.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                        return JsonValue(p.Value);
                }
                return null;
            }

            if (row is IDictionary<string, object?> dict)
            {
                foreach (var kv in dict)
                {
                    if (string.Equals(kv.Key, propertyName, StringComparison.OrdinalIgnoreCase))
                        return kv.Value;
                }
            }

            var prop = row.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            return prop?.GetValue(row);
        }

        private static object? JsonValue(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.TryGetInt64(out var l) ? l : value.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => value.GetRawText()
        };

        private static bool IsEmptyId(object? value)
        {
            if (value == null) return true;
            if (value is string s) return string.IsNullOrWhiteSpace(s) || s == "0";
            try { return Convert.ToDecimal(value, CultureInfo.InvariantCulture) == 0; }
            catch { return false; }
        }

        private static string ToQueryKey(string propertyName)
        {
            if (string.IsNullOrEmpty(propertyName)) return propertyName;
            return char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
        }

        private static void AppendExtras(List<string> query, object? extras)
        {
            if (extras == null) return;
            if (extras is JsonElement je && je.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in je.EnumerateObject())
                {
                    var val = JsonValue(p.Value);
                    if (val == null) continue;
                    query.Add(ToQueryKey(p.Name) + "=" + Uri.EscapeDataString(Convert.ToString(val, CultureInfo.InvariantCulture) ?? ""));
                }
                return;
            }

            foreach (var prop in extras.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var val = prop.GetValue(extras);
                if (val == null) continue;
                query.Add(ToQueryKey(prop.Name) + "=" + Uri.EscapeDataString(Convert.ToString(val, CultureInfo.InvariantCulture) ?? ""));
            }
        }
    }

    public interface IPageViewServiceAware
    {
        void AttachServices(IServiceProvider serviceProvider);
    }
}

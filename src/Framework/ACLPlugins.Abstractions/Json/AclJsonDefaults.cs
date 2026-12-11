using System;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ACLPlugins.Abstractions.Json
{
    /// <summary>
    /// 全框架唯一的 JSON 序列化配置源。
    /// 所有 HTTP 管道、命令管道、参数绑定共享同一个实例，新增 Converter 只改这一处。
    /// </summary>
    public static class AclJsonDefaults
    {
        private static readonly object CollectibleGate = new();
        private static readonly ConditionalWeakTable<AssemblyLoadContext, WeakReference<JsonSerializerOptions>> CollectibleOptions = CreateCollectibleTable();
        private static readonly ConditionalWeakTable<AssemblyLoadContext, WeakReference<JsonSerializerOptions>> CollectibleJsInteropOptions = CreateCollectibleTable();

        private static ConditionalWeakTable<AssemblyLoadContext, WeakReference<JsonSerializerOptions>> CreateCollectibleTable()
        {
            var table = new ConditionalWeakTable<AssemblyLoadContext, WeakReference<JsonSerializerOptions>>();
            ACLPlugins.Abstractions.Reflection.PluginTypeCaches.Register(new DelegateResettable(() => table.Clear()));
            return table;
        }

        private sealed class DelegateResettable(Action reset) : ACLPlugins.Abstractions.Reflection.PluginTypeCaches.IResettable
        {
            public void Reset() => reset();
        }

        /// <summary>
        /// 全框架共享的唯一 JsonSerializerOptions 实例。
        /// 涵盖输入（string→long）和输出（long→string）两个方向。
        /// </summary>
        public static JsonSerializerOptions Options { get; } = CreateOptions();

        /// <summary>插件类型用独立的 JSON 配置，随插件一起卸载。</summary>
        public static JsonSerializerOptions OptionsFor(Type? type)
            => ResolveOptionsFor(type, Options, CollectibleOptions, CreateOptions);

        private static JsonSerializerOptions ResolveOptionsFor(
            Type? type,
            JsonSerializerOptions fallback,
            ConditionalWeakTable<AssemblyLoadContext, WeakReference<JsonSerializerOptions>> table,
            Func<JsonSerializerOptions> factory)
        {
            var collectibleType = ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.FindCollectibleType(type);
            if (collectibleType == null)
                return fallback;

            var alc = AssemblyLoadContext.GetLoadContext(collectibleType.Assembly);
            if (alc == null || !alc.IsCollectible)
                return fallback;

            if (table.TryGetValue(alc, out var weak) && weak.TryGetTarget(out var cached))
                return cached;

            lock (CollectibleGate)
            {
                if (table.TryGetValue(alc, out weak) && weak.TryGetTarget(out cached))
                    return cached;

                var created = factory();
                ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.AnchorToCollectibleType(collectibleType, created);
                table.AddOrUpdate(alc, new WeakReference<JsonSerializerOptions>(created));
                return created;
            }
        }

        /// <summary>当前插件容器使用的 JSON 配置，随容器释放。</summary>
        public sealed class ShellJsonOptions
        {
            public JsonSerializerOptions Options { get; } = CreateOptions();
        }

        /// <summary>新建独立的 JSON 配置实例。</summary>
        public static JsonSerializerOptions CreateFreshOptions() => CreateOptions();

        /// <summary>
        /// Blazor ↔ Vue JSInterop 专用：long 输出为字符串，枚举保持数字（与列 options.value 对齐）。
        /// </summary>
        public static JsonSerializerOptions JsInteropOptions { get; } = CreateJsInteropOptions();

        /// <summary>插件条目类型的 JSInterop 序列化配置，随插件一起卸载。</summary>
        public static JsonSerializerOptions JsInteropOptionsFor(Type? type)
            => ResolveOptionsFor(type, JsInteropOptions, CollectibleJsInteropOptions, CreateJsInteropOptions);

        private static JsonSerializerOptions CreateOptions()
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                NumberHandling = JsonNumberHandling.AllowReadingFromString,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                ReferenceHandler = ReferenceHandler.IgnoreCycles,
                TypeInfoResolver = CreateTypeInfoResolver()
            };
            options.Converters.Add(new JsonStringEnumConverter());
            options.Converters.Add(new LongToStringConverter());
            options.Converters.Add(new NullableLongToStringConverter());
            return options;
        }

        /// <summary>
        /// 仅供需要额外 Converter 的场景（如 DataOperations）创建扩展副本。
        /// 基础配置与 Options 完全一致，再追加调用方自己的专属转换器。
        /// </summary>
        public static JsonSerializerOptions CreateExtended()
        {
            // JsonSerializerOptions 的拷贝构造函数会复制所有设置和 Converter
            return new JsonSerializerOptions(Options);
        }

        private static JsonSerializerOptions CreateJsInteropOptions()
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                NumberHandling = JsonNumberHandling.AllowReadingFromString,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                ReferenceHandler = ReferenceHandler.IgnoreCycles,
                TypeInfoResolver = CreateTypeInfoResolver()
            };
            options.Converters.Add(new LongToStringConverter());
            options.Converters.Add(new NullableLongToStringConverter());
            return options;
        }

        /// <summary>
        /// 创建自动过滤实体导航属性的 <see cref="DefaultJsonTypeInfoResolver"/>，保留子表集合并应用 <c>[DataMask]</c> 脱敏。
        /// 自动屏蔽单体实体导航属性与非集合 <c>[NotMapped]</c> 属性，防止循环引用与触发懒加载。
        /// </summary>
        public static DefaultJsonTypeInfoResolver CreateTypeInfoResolver()
        {
            var resolver = new DefaultJsonTypeInfoResolver();
            resolver.Modifiers.Add(jsonTypeInfo =>
            {
                if (IsManagedEntityType(jsonTypeInfo.Type))
                {
                    foreach (var prop in jsonTypeInfo.Properties)
                    {
                        // 1. 若属性类型本身是单体实体（如 detail.Order, product.Supplier），自动禁止序列化，彻底阻断双向循环
                        // 排除的属性去掉 getter：System.Text.Json 先取值再问 ShouldSerialize，
                        // 光设 ShouldSerialize 仍会调 getter 触发懒加载查库；没有 getter 的属性序列化时不读。关联输入统一通过外键，导航对象不参与反序列化。
                        if (IsManagedEntityType(prop.PropertyType))
                        {
                            prop.Get = null;
                            prop.Set = null;
                        }
                        // 2. 若属性非集合且标记了 [NotMapped]，也自动禁止序列化
                        else if (!typeof(System.Collections.IEnumerable).IsAssignableFrom(prop.PropertyType) &&
                                 prop.AttributeProvider?.IsDefined(typeof(System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute), true) == true)
                        {
                            prop.Get = null;
                        }
                    }
                }

                // 3. 全局字段级脱敏：若属性标记了 [DataMask]，自动在序列化时通过 MaskHelper 脱敏输出
                foreach (var prop in jsonTypeInfo.Properties)
                {
                    if (prop.PropertyType == typeof(string) && prop.Get != null)
                    {
                        var maskAttr = (ACLPlugins.Core.Security.DataMaskAttribute?)prop.AttributeProvider?
                            .GetCustomAttributes(typeof(ACLPlugins.Core.Security.DataMaskAttribute), true)
                            .FirstOrDefault();

                        if (maskAttr != null)
                        {
                            var originalGet = prop.Get;
                            prop.Get = obj =>
                            {
                                var rawValue = originalGet(obj) as string;
                                return ACLPlugins.Core.Security.MaskHelper.Mask(rawValue, maskAttr);
                            };
                        }
                    }
                }
            });
            return resolver;
        }

        /// <summary>
        /// 判断类型是否继承自 ManagedEntity 或 BaseEntity（通过类型名称递归判断，解耦 Core 程序集依赖）
        /// </summary>
        public static bool IsManagedEntityType(Type? type)
        {
            if (type == null || type == typeof(object) || type == typeof(string) || type.IsValueType)
                return false;

            var current = type;
            while (current != null && current != typeof(object))
            {
                if (current.Name == "ManagedEntity" || current.Name == "BaseEntity")
                    return true;
                current = current.BaseType;
            }
            return false;
        }
    }
}

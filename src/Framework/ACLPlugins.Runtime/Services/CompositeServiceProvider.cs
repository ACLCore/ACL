using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.Runtime.Services
{
    public class CompositeServiceProvider : IServiceProvider
    {
        private readonly IServiceProvider _primary;
        private readonly IServiceProvider _secondary;

        public CompositeServiceProvider(IServiceProvider primary, IServiceProvider secondary)
        {
            _primary = primary;
            _secondary = secondary;
        }

        public object? GetService(Type serviceType)
        {
            // IEnumerable<T>：MS DI 无注册时仍返回空数组（非 null），需合并 Host + Shell 两侧
            if (serviceType.IsGenericType &&
                serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                return MergeEnumerables(serviceType);
            }

            // 避免插件的 AddLogging() 或其他注册覆盖了宿主的 ASP.NET Core MVC 和 Options 配置
            if (serviceType.Namespace != null &&
               (serviceType.Namespace.StartsWith("Microsoft.Extensions.Options") ||
                serviceType.Namespace.StartsWith("Microsoft.AspNetCore")))
            {
                return _secondary.GetService(serviceType);
            }

            var service = _primary.GetService(serviceType);
            if (service != null)
            {
                return service;
            }

            return _secondary.GetService(serviceType);
        }

        private object MergeEnumerables(Type enumerableType)
        {
            var itemType = enumerableType.GenericTypeArguments[0];
            var primaryItems = AsObjectArray(_primary.GetService(enumerableType));
            var secondaryItems = AsObjectArray(_secondary.GetService(enumerableType));

            if (primaryItems.Length == 0 && secondaryItems.Length == 0)
            {
                return Array.CreateInstance(itemType, 0);
            }

            // 按引用去重，保留 Primary 优先顺序，再追加 Secondary 独有项
            var merged = new List<object>(primaryItems.Length + secondaryItems.Length);
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var item in primaryItems.Concat(secondaryItems))
            {
                if (item == null || !seen.Add(item)) continue;
                merged.Add(item);
            }

            var result = Array.CreateInstance(itemType, merged.Count);
            for (var i = 0; i < merged.Count; i++)
            {
                result.SetValue(merged[i], i);
            }

            return result;
        }

        private static object[] AsObjectArray(object? service)
        {
            if (service is not IEnumerable enumerable || service is string)
            {
                return Array.Empty<object>();
            }

            return enumerable.Cast<object?>().Where(x => x != null).Cast<object>().ToArray();
        }

        private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceEqualityComparer Instance = new();

            public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}

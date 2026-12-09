using System;
using System.Linq;
using System.Reflection;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 修改保存时载荷可能只带变更列：未变更的列按库里的值算，不能把缺省值当成新值。
    /// </summary>
    public static class DirtyValue
    {
        public static bool IsDirty(ManagedEntity incoming, string propertyName)
            => incoming.GetDirtyProperties().Any(p => string.Equals(p.Name, propertyName, StringComparison.Ordinal));

        public static T Pick<T>(ManagedEntity incoming, string propertyName, T incomingValue, T storedValue)
            => IsDirty(incoming, propertyName) ? incomingValue : storedValue;

        /// <summary>按属性名读值。软链接出来的同名实体不是同一个 CLR 类型，跨副本只能按名字取。</summary>
        public static T? Get<T>(object entity, string propertyName)
        {
            var prop = entity.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null)
                throw new InvalidOperationException($"{entity.GetType().Name} 没有属性 {propertyName}。");
            var value = prop.GetValue(entity);
            return value == null ? default : (T)value;
        }

        public static void Set(object entity, string propertyName, object? value)
        {
            var prop = entity.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null || !prop.CanWrite)
                throw new InvalidOperationException($"{entity.GetType().Name} 没有可写属性 {propertyName}。");
            prop.SetValue(entity, value);
        }
    }
}

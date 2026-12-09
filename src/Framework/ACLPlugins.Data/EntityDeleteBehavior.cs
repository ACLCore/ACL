using System;
using System.Collections.Concurrent;
using System.Reflection;
using ACLPlugins.Core.Framework;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 实现了 <see cref="ISoftDelete"/> 且未标 <see cref="HardDeleteAttribute"/> 时，DeleteAsync 走软删。
    /// </summary>
    public static class EntityDeleteBehavior
    {
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, bool> Cache = new();

        public static bool UsesSoftDelete(Type entityType)
        {
            if (entityType == null) throw new ArgumentNullException(nameof(entityType));
            return Cache.GetOrAdd(entityType, static t =>
            {
                if (!typeof(ISoftDelete).IsAssignableFrom(t))
                    return false;
                return t.GetCustomAttribute<HardDeleteAttribute>(inherit: true) == null;
            });
        }
    }
}

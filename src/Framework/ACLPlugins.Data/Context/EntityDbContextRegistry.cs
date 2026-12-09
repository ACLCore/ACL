using ACLPlugins.Core.Framework;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Reflection;

namespace ACLPlugins.Data
{
    /// <summary>实体名/表名 → 类型（弱引用值，插件卸载后条目自动失效）。</summary>
    public static class EntityRegistry
    {
        private static ConcurrentDictionary<string, WeakReference<Type>> _byName = new(StringComparer.OrdinalIgnoreCase);

        private static readonly System.Threading.AsyncLocal<RegistrationBatch?> pending = new();
        private static readonly object registrationGate = new();

        /// <summary>Stage candidate-shell registrations. Disposal without Commit leaves the active registry intact.</summary>
        public static RegistrationBatch BeginRegistration() => new();

        public sealed class RegistrationBatch : IDisposable
        {
            private readonly RegistrationBatch? previous;
            private readonly ConcurrentDictionary<string,Type> types = new(StringComparer.OrdinalIgnoreCase);
            private bool disposed;
            internal RegistrationBatch() { previous=pending.Value;pending.Value=this; }
            internal bool TryGet(string name,out Type? type) => types.TryGetValue(name,out type);
            internal void Put(string name,Type type) => types[name]=type;
            public void Commit()
            {
                if(disposed)throw new ObjectDisposedException(nameof(RegistrationBatch));
                if(previous!=null) {
                    foreach(var pair in types)previous.Put(pair.Key,pair.Value);
                    return;
                }
                lock(registrationGate) {
                    var next=new ConcurrentDictionary<string,WeakReference<Type>>(_byName,StringComparer.OrdinalIgnoreCase);
                    foreach(var pair in types)next[pair.Key]=new WeakReference<Type>(pair.Value);
                    System.Threading.Volatile.Write(ref _byName,next);
                }
            }
            public void Dispose()
            {
                if(disposed)return;
                disposed=true;
                pending.Value=previous;
                types.Clear();
            }
        }

        public static void RegisterAssembly(Assembly assembly)
        {
            var entityTypes = assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && typeof(ManagedEntity).IsAssignableFrom(t) || t.GetCustomAttribute<TableAttribute>() != null);

            foreach (var type in entityTypes)
            {
                RegisterType(type);
            }
        }

        public static void RegisterType(Type type)
        {
            Put(type.Name, type);
            var tableAttr = type.GetCustomAttribute<TableAttribute>();
            if (tableAttr != null && !string.IsNullOrEmpty(tableAttr.Name))
            {
                Put(tableAttr.Name, type);
            }
        }

        public static void Register<TEntity>() where TEntity : class
        {
            Put(typeof(TEntity).Name, typeof(TEntity));
        }

        /// <summary>按实体名或表名查找；空名与未注册返回 null。</summary>
        public static Type? GetEntityType(string entityName)
        {
            if(!string.IsNullOrEmpty(entityName) && pending.Value?.TryGet(entityName,out var staged)==true)return staged;
            var current=System.Threading.Volatile.Read(ref _byName);
            if (string.IsNullOrEmpty(entityName) || !current.TryGetValue(entityName, out var weak))
            {
                return null;
            }

            if (weak.TryGetTarget(out var type))
            {
                return type;
            }

            // 目标已回收：按引用相等移除，避免误删并发写入的新条目。
            current.TryRemove(new KeyValuePair<string, WeakReference<Type>>(entityName, weak));
            return null;
        }

        public static bool ContainsEntity(string entityName)
        {
            return GetEntityType(entityName) != null;
        }

        private static void Put(string key, Type type)
        {
            if(pending.Value is {} batch) { batch.Put(key,type);return; }
            lock(registrationGate) _byName[key] = new WeakReference<Type>(type);
        }
    }
}

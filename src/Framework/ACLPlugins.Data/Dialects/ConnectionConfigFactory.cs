using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Services;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using SqlSugar;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 连接配置的唯一组装入口：宿主注册和测试都从这里拿，命名、大小写、Id 注入和审计字段在各库一致。
    /// </summary>
    public static class ConnectionConfigFactory
    {
        private static readonly ConcurrentDictionary<SqlSugar.DbType, ICacheService> EntityCaches = new();

        public static SqlSugar.ConnectionConfig Create(
            string configId,
            string connectionString,
            SqlSugar.DbType dbType,
            bool isAutoClose = true,
            long slowSqlThresholdMs = SqlExecutionLog.DefaultSlowSqlThresholdMs)
        {
            return new SqlSugar.ConnectionConfig()
            {
                ConfigId = configId,
                DbType = dbType,
                ConnectionString = connectionString,
                IsAutoCloseConnection = isAutoClose,
                MoreSettings = new ConnMoreSettings
                {
                    IsAutoToUpper = false,
                    // 物理名的大小写由配置决定。关掉自动折写，避免 SqlSugar 再改一次。
                    PgSqlIsAutoToLower = false,
                    PgSqlIsAutoToLowerCodeFirst = false,
                    PgSqlIsAutoToLowerSchema = false
                },
                ConfigureExternalServices = new ConfigureExternalServices
                {
                    ReflectionInoCacheService = EntityCaches.GetOrAdd(dbType, _ => new DialectEntityCache()),
                    EntityService = (property, column) => SqlSugarEntityMapping.ConfigureColumn(property, column, dbType),
                    EntityNameService = (type, entity) => SqlSugarEntityMapping.ConfigureTable(type, entity, dbType)
                },
                AopEvents = new AopEvents
                {
                    // 只记带占位符的 SQL，不内联参数值（见 SqlExecutionLog）
                    OnLogExecuting = SqlExecutionLog.OnExecuting,
                    OnLogExecuted = (sql, _) => SqlExecutionLog.OnExecuted(sql, slowSqlThresholdMs),
                    OnError = _ => SqlExecutionLog.OnError(),
                    DataExecuted = (_, entityInfo) => (entityInfo.EntityValue as ACLPlugins.Core.Framework.ManagedEntity)?.MarkOld(),
                    DataExecuting = (oldValue, entityInfo) =>
                    {
                        // 租约表主键就是 workerId（0 合法），且登记发生在 IdGenerator 创建之前：
                        // 绝不能把 WorkerId=0 当成「未赋值 long 主键」去调 Snowflake。
                        if (entityInfo.EntityValue is SysIdWorkerLease)
                            return;

                        // 自动为 long 类型主键且初始值为 0 的实体无感注入客户端 Snowflake ID
                        if (entityInfo.EntityColumnInfo.IsPrimarykey &&
                            entityInfo.EntityColumnInfo.PropertyInfo?.PropertyType == typeof(long) &&
                            entityInfo.OperationType == DataFilterType.InsertByObject)
                        {
                            if (oldValue is long longVal && longVal == 0L)
                            {
                                entityInfo.SetValue(EntityRuntime.NextLongId());
                            }
                        }

                        // 处理审计字段
                        if (entityInfo.EntityColumnInfo.PropertyName == "CreatedAt" && entityInfo.OperationType == DataFilterType.InsertByObject)
                        {
                            entityInfo.SetValue(DateTime.UtcNow);
                        }
                        if (entityInfo.EntityColumnInfo.PropertyName == "UpdatedAt" && (entityInfo.OperationType == DataFilterType.InsertByObject || entityInfo.OperationType == DataFilterType.UpdateByObject))
                        {
                            entityInfo.SetValue(DateTime.UtcNow);
                        }
                    }
                }
            };
        }

        private sealed class DialectEntityCache : ICacheService, ACLPlugins.Abstractions.Reflection.PluginTypeCaches.IResettable
        {
            private readonly ConcurrentDictionary<string, object> _nonCollectible = new(StringComparer.Ordinal);
            private readonly ConcurrentDictionary<string, WeakReference<object>> _collectible = new(StringComparer.Ordinal);

            public DialectEntityCache()
            {
                ACLPlugins.Abstractions.Reflection.PluginTypeCaches.Register(this);
            }

            public void Reset() => _collectible.Clear();

            public void Add<V>(string key, V value)
            {
                if (value == null) return;
                StoreValue(key, value, ResolveAnchorType(typeof(V), value));
            }

            public void Add<V>(string key, V value, int cacheDurationInSeconds) => Add(key, value);

            public bool ContainsKey<V>(string key) => TryReadValid<V>(key, out _);

            public V Get<V>(string key) => TryReadValid<V>(key, out var val) ? val : default!;

            public IEnumerable<string> GetAllKey<V>() => _nonCollectible.Keys.Concat(_collectible.Keys);

            public V GetOrCreate<V>(string cacheKey, Func<V> create, int cacheDurationInSeconds = int.MaxValue)
            {
                if (TryReadValid<V>(cacheKey, out var cached))
                    return cached;

                var created = create();
                if (created is EntityInfo info)
                    info.Columns.RemoveAll(c => c.IsIgnore);

                if (created != null)
                    StoreValue(cacheKey, created, ResolveAnchorType(typeof(V), created));

                return created;
            }

            public void Remove<V>(string key)
            {
                _nonCollectible.TryRemove(key, out _);
                _collectible.TryRemove(key, out _);
            }

            private bool TryReadValid<V>(string key, out V value)
            {
                if (_nonCollectible.TryGetValue(key, out var permanent) && permanent is V permTyped)
                {
                    value = permTyped;
                    return true;
                }

                if (_collectible.TryGetValue(key, out var weak) && weak.TryGetTarget(out var target) && target is V weakTyped)
                {
                    // 旧插件停用后，不让新版本同名类型读到旧的列映射
                    if (target is EntityInfo entityInfo && !ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.IsActiveContext(entityInfo.Type))
                    {
                        _collectible.TryRemove(key, out _);
                        value = default!;
                        return false;
                    }

                    value = weakTyped;
                    return true;
                }

                value = default!;
                return false;
            }

            private void StoreValue(string key, object value, Type? collectibleOwner)
            {
                if (collectibleOwner == null)
                {
                    _nonCollectible[key] = value;
                    return;
                }

                ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.AnchorToCollectibleType(collectibleOwner, value);
                _collectible[key] = new WeakReference<object>(value);
            }

            private static Type? ResolveAnchorType(Type valueType, object instance)
            {
                if (instance is EntityInfo info && info.Type?.Assembly.IsCollectible == true)
                    return info.Type;
                return ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.FindCollectibleType(valueType)
                    ?? ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.FindCollectibleType(instance.GetType());
            }
        }
    }
}

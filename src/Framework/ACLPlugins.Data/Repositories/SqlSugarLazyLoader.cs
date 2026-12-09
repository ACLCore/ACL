using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using SqlSugar;

namespace ACLPlugins.Data
{
    /// <summary>
    /// SqlSugar adapter for <see cref="IEntityLazyLoader"/>: queries run on the scope's own client,
    /// reusing its connection, transaction and principal filters (required for read-your-writes).
    /// </summary>
    public class SqlSugarLazyLoader : IEntityLazyLoader, IDisposable
    {
        private readonly ISqlSugarClient _db;
        private readonly IServiceProvider? _services;
        private bool _disposed;

        /// <summary>
        /// 无显式请求容器的重载，查询时从 <see cref="ACLPlugins.Abstractions.AppServices.Current"/> 获取环境容器并应用行范围。
        /// 仅在完全无请求容器的系统级代码（如启动、迁移、后台任务）中不套行范围。
        /// </summary>
        public SqlSugarLazyLoader(ISqlSugarClient db) : this(db, null) { }

        /// <summary>本加载器所用的库（数据层规则取同一个库用）。</summary>
        internal ISqlSugarClient Db => _db;

        /// <summary>
        /// 请求容器内：懒加载与网关列表、includes 预加载走同一个读取行范围
        /// （<see cref="ACLPlugins.Data.Security.EntityRowFilters.ApplyAsync{T}"/>），
        /// 访问导航属性拿到的子行与显式 includes 完全一致。
        /// </summary>
        public SqlSugarLazyLoader(ISqlSugarClient db, IServiceProvider? services)
        {
            _db = db;
            _services = services;
        }

        public List<TEntity> QueryByForeignKey<TEntity>(string foreignKeyProperty, object? foreignKeyValue)
            where TEntity : class, new()
            => Query<TEntity, List<TEntity>>(client =>
            {
                // 列名走方言翻译（带引号，与建表的物理名一致）。
                // 同事务种子插入读 Details 导航时会走到这里。
                var col = TranslatedColumn<TEntity>(client, foreignKeyProperty);
                var result = Scoped(client.Queryable<TEntity>()
                    .Where($"{col} = @id", new { id = foreignKeyValue })).ToList();
                foreach (var entity in result) Attach(entity);
                return result;
            });

        public TEntity? QueryById<TEntity>(object? id) where TEntity : class, new()
            => Query<TEntity, TEntity?>(client =>
            {
                var col = TranslatedColumn<TEntity>(client, "Id");
                var entity = Scoped(client.Queryable<TEntity>().Where($"{col} = @id", new { id })).First();
                Attach(entity);
                return entity;
            });

        /// <summary>
        /// 属性名 → 与建表一致的方言列名（含 Oracle 引号大小写）。唯一入口，不做大小写回落。
        /// </summary>
        private static string TranslatedColumn<TEntity>(ISqlSugarClient client, string propertyName)
        {
            var info = client.EntityMaintenance.GetEntityInfo<TEntity>();
            var column = info.Columns.FirstOrDefault(c =>
                string.Equals(c.PropertyName, propertyName, StringComparison.OrdinalIgnoreCase))
                ?? info.Columns.FirstOrDefault(c => c.IsPrimarykey
                    && string.Equals(propertyName, "Id", StringComparison.OrdinalIgnoreCase));
            var name = string.IsNullOrEmpty(column?.DbColumnName)
                ? (column?.PropertyName ?? propertyName)
                : column.DbColumnName;
            return client.Queryable<TEntity>().QueryBuilder.Builder.GetTranslationColumnName(name);
        }

        private TResult Query<TEntity, TResult>(Func<ISqlSugarClient, TResult> query)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            using (ManagedEntity.SuspendTracking())
                return query(SqlSugarDbRouter.Resolve(_db, typeof(TEntity)));
        }

        private ISugarQueryable<TEntity> Scoped<TEntity>(ISugarQueryable<TEntity> query) where TEntity : class, new()
        {
            var services = _services ?? ACLPlugins.Abstractions.AppServices.Current;
            if (services == null) return query;
            // 懒加载是同步导航 getter，只能同步等行范围。行过滤器是插件代码，可能真正异步且不写 ConfigureAwait(false)：
            // 若在调用方的同步上下文（Blazor 电路是单线程）里等，续体排回被堵住的线程就死锁。
            // 所以在“没有同步上下文”的环境里求范围：续体走线程池，堵住当前线程也不影响它们完成。
            return RunDetached(() => ACLPlugins.Data.Security.EntityRowFilters.ApplyAsync(query, services));
        }

        /// <summary>
        /// 同步等待一个异步计算，且该计算的续体不会排回调用方的同步上下文/调度器。
        /// 执行上下文（AsyncLocal：当前容器、当前用户、LoadAll）照常流动。
        /// 默认调度器下只临时摘掉同步上下文（同步完成时不换线程）；自定义调度器下改用线程池执行。
        /// </summary>
        internal static T RunDetached<T>(Func<Task<T>> work)
        {
            if (TaskScheduler.Current != TaskScheduler.Default)
                return Task.Run(work).GetAwaiter().GetResult();

            var previous = SynchronizationContext.Current;
            if (previous == null)
                return work().GetAwaiter().GetResult();

            SynchronizationContext.SetSynchronizationContext(null);
            Task<T> task;
            try { task = work(); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
            return task.GetAwaiter().GetResult();
        }

        private void Attach(object? entity)
        {
            if (entity is ManagedEntity managed) managed.AttachLazyLoader(this);
        }

        // The DI scope owns the database client. Do not dispose it here.
        public void Dispose() => _disposed = true;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 只允许读和插入的仓储。以封闭泛型 <c>IRepository&lt;T&gt;</c> 注册后，
    /// 数据网关与任何注入该仓储的服务都无法改写或删除这些行。
    /// </summary>
    public sealed class AppendOnlyRepository<TEntity> : IRepository<TEntity> where TEntity : class, new()
    {
        private readonly SqlSugarRepository<TEntity> _inner;

        public AppendOnlyRepository(ISqlSugarClient db, ICurrentUserService? currentUser = null)
        {
            _inner = new SqlSugarRepository<TEntity>(db, currentUser);
        }

        public Task<TEntity?> FindAsync(object[] keyValues, CancellationToken cancellationToken = default)
            => _inner.FindAsync(keyValues, cancellationToken);

        public Task<TEntity?> FindAsync(object keyValue, CancellationToken cancellationToken = default)
            => _inner.FindAsync(keyValue, cancellationToken);

        public Task<List<TEntity>> GetListAsync(CancellationToken cancellationToken = default)
            => _inner.GetListAsync(cancellationToken);

        public Task<List<TEntity>> GetListAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
            => _inner.GetListAsync(predicate, cancellationToken);

        public Task<PagedResult<TEntity>> GetPagedListAsync(int skipCount, int maxResultCount, string sorting, CancellationToken cancellationToken = default)
            => _inner.GetPagedListAsync(skipCount, maxResultCount, sorting, cancellationToken);

        public Task<int> GetCountAsync(CancellationToken cancellationToken = default)
            => _inner.GetCountAsync(cancellationToken);

        public Task<int> GetCountAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
            => _inner.GetCountAsync(predicate, cancellationToken);

        public Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
            => _inner.AnyAsync(predicate, cancellationToken);

        public Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
            => _inner.FirstOrDefaultAsync(predicate, cancellationToken);

        public Task<List<TResult>> SelectAsync<TResult>(
            Expression<Func<TEntity, bool>> predicate,
            Expression<Func<TEntity, TResult>> selector,
            CancellationToken cancellationToken = default)
            => _inner.SelectAsync(predicate, selector, cancellationToken);

        public IQueryable<TEntity> GetQueryable() => _inner.GetQueryable();

        public Task<TEntity> InsertAsync(TEntity entity, CancellationToken cancellationToken = default)
            => _inner.InsertAsync(entity, cancellationToken);

        public Task InsertManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
            => _inner.InsertManyAsync(entities, cancellationToken);

        public Task<TEntity> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default) => throw Rejected();

        public Task UpdateManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) => throw Rejected();

        public Task DeleteAsync(TEntity entity, CancellationToken cancellationToken = default) => throw Rejected();

        public Task DeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default) => throw Rejected();

        public Task DeleteManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) => throw Rejected();

        public Task HardDeleteAsync(TEntity entity, CancellationToken cancellationToken = default) => throw Rejected();

        public Task HardDeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default) => throw Rejected();

        private static InvalidOperationException Rejected()
            => new($"{typeof(TEntity).Name} 为只追加审计表，不允许修改或删除。");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Data
{
    public interface IRepository<TEntity> where TEntity : class
    {
        Task<TEntity?> FindAsync(object[] keyValues, CancellationToken cancellationToken = default);
        Task<TEntity?> FindAsync(object keyValue, CancellationToken cancellationToken = default);
        
        Task<List<TEntity>> GetListAsync(CancellationToken cancellationToken = default);
        Task<List<TEntity>> GetListAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        
        Task<PagedResult<TEntity>> GetPagedListAsync(int skipCount, int maxResultCount, string sorting, CancellationToken cancellationToken = default);
        
        Task<TEntity> InsertAsync(TEntity entity, CancellationToken cancellationToken = default);
        Task InsertManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);
        
        Task<TEntity> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default);
        Task UpdateManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);
        
        /// <summary>
        /// 业务删除。实现 <see cref="ISoftDelete"/> 且未标 <c>[HardDelete]</c> 时软删；否则物理删行。
        /// </summary>
        Task DeleteAsync(TEntity entity, CancellationToken cancellationToken = default);
        Task DeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        Task DeleteManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

        /// <summary>
        /// 物理删除行。未标 <c>[HardDelete]</c> 的实体，业务删除请用 <see cref="DeleteAsync"/>。
        /// </summary>
        Task HardDeleteAsync(TEntity entity, CancellationToken cancellationToken = default);
        Task HardDeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        
        Task<int> GetCountAsync(CancellationToken cancellationToken = default);
        Task<int> GetCountAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);

        Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        Task<List<TResult>> SelectAsync<TResult>(Expression<Func<TEntity, bool>> predicate, Expression<Func<TEntity, TResult>> selector, CancellationToken cancellationToken = default);

        IQueryable<TEntity> GetQueryable();
    }
}

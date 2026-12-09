using System;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 事务句柄。SqlSugar 写操作即时执行，本接口只负责 Begin / Commit / Rollback，没有变更缓冲区。
    /// </summary>
    public interface IUnitOfWork : IDisposable
    {
        Task BeginTransactionAsync(CancellationToken cancellationToken = default);
        Task CommitTransactionAsync(CancellationToken cancellationToken = default);
        Task RollbackTransactionAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 按实体类型解析连接（多库时走实体上的 DatabaseAttribute）。
    /// 每个库一条本地事务；作用域内任一库失败则对尚未提交的库全部回滚。
    /// </summary>
    public interface IUnitOfWork<TEntity> : IUnitOfWork where TEntity : class
    {
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 表示一个跨越多个数据库或上下文的原生事务作用域。
    /// 如果在释放（Dispose）此作用域之前未调用 CommitAsync，将自动触发事务回滚。
    /// </summary>
    public interface ITransactionScope : IAsyncDisposable, IDisposable
    {
        Task CommitAsync(CancellationToken cancellationToken = default);
    }
}

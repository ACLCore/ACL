using System;
using System.Threading.Tasks;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 管理跨表、跨库的事务作用域。同一库共用一条事务；不同库各自 Begin，失败则全部 Rollback（未提交的连接）。
    /// </summary>
    public interface IUnitOfWorkManager
    {
        /// <summary>
        /// 在包含所有指定实体类型的事务作用域内执行给定的业务逻辑操作。
        /// 如果发生异常，所有已开启的事务将会被自动回滚。
        /// </summary>
        /// <param name="action">要执行的业务逻辑。</param>
        /// <param name="entityTypes">需要纳入事务管理的实体类型列表。</param>
        Task ExecuteTransactionAsync(Func<Task> action, params Type[] entityTypes);

        /// <summary>
        /// 开启一个包含所有指定实体类型的事务作用域（建议使用 'using' 语法块）。
        /// 请确保在返回的作用域上调用 CommitAsync()，否则在作用域释放 (Dispose) 时会自动回滚事务。
        /// </summary>
        /// <param name="entityTypes">需要纳入事务管理的实体类型列表。</param>
        Task<ITransactionScope> BeginScopeAsync(params Type[] entityTypes);
    }
}

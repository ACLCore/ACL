using SqlSugar;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 同一作用域连接共享本地事务，每次 Begin 都持有独立参与句柄。
    /// 嵌套作用域只投票；连接事务的创建者负责最终提交或回滚。
    /// </summary>
    public class SqlSugarUnitOfWork<TEntity> : IUnitOfWork<TEntity>, IUnitOfWorkParticipantFactory, ITransactionCommitGuard where TEntity : class
    {
        private readonly ISqlSugarClient _db;
        private readonly ISqlSugarClient _root;
        private readonly Stack<SqlSugarTransactionParticipation> _participations = new();

        public SqlSugarUnitOfWork(ISqlSugarClient db)
        {
            ArgumentNullException.ThrowIfNull(db);
            _root = db;
            _db = SqlSugarDbRouter.Resolve(db, typeof(TEntity));
        }

        IUnitOfWork IUnitOfWorkParticipantFactory.CreateParticipant() => new SqlSugarUnitOfWork<TEntity>(_root);

        object? ITransactionCommitGuard.TransactionKey
            => _participations.TryPeek(out var participation) ? participation.TransactionKey : null;

        void ITransactionCommitGuard.EnsureCanCommit(int completingParticipants)
        {
            if (_participations.TryPeek(out var participation)) participation.EnsureCanCommit(completingParticipants);
        }

        public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
            => _participations.Push(await SqlSugarTransactionParticipation.BeginAsync(_db, cancellationToken));

        public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (!_participations.TryPeek(out var participation)) return;
            await participation.CommitAsync(cancellationToken);
            _participations.Pop();
        }

        public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (!_participations.TryPop(out var participation)) return;
            // Cleanup must run even when the operation's cancellation token was cancelled.
            await participation.RollbackAsync();
        }

        public void Dispose()
        {
            while (_participations.Count > 0)
                RollbackTransactionAsync().GetAwaiter().GetResult();
        }
    }
}

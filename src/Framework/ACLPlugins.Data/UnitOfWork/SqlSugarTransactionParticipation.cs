using System.Runtime.CompilerServices;
using SqlSugar;

namespace ACLPlugins.Data;

/// <summary>
/// SqlSugar 嵌套工作单元事务参与器：同一连接上由发起者开启事务，嵌套参与者共享事务并仅表决提交/回滚。
/// 跨实体共享同一连接的事务，不会在不同作用域连接间共享或创建独立子事务。
/// </summary>
internal sealed class SqlSugarTransactionParticipation
{
    private static readonly ConditionalWeakTable<IAdo, ConnectionState> States = new();
    private readonly IAdo _ado;
    private readonly ConnectionState _state;
    private readonly bool _owner;
    private bool _completed;

    private sealed class ConnectionState
    {
        public int Participants;
        public bool RollbackOnly;
        public bool Finished;
    }

    private SqlSugarTransactionParticipation(IAdo ado, ConnectionState state, bool owner)
        => (_ado, _state, _owner) = (ado, state, owner);

    public static async Task<SqlSugarTransactionParticipation> BeginAsync(ISqlSugarClient db, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var ado = db.Ado;
        if (States.TryGetValue(ado, out var existing))
        {
            existing.Participants++;
            return new(ado, existing, false);
        }

        // A manually opened transaction has no framework owner; do not accidentally commit it.
        if (ado.Transaction != null)
            throw new InvalidOperationException("The connection already has a transaction outside IUnitOfWork.");

        await ado.BeginTranAsync();
        var state = new ConnectionState { Participants = 1 };
        States.Add(ado, state);
        return new(ado, state, true);
    }

    public object TransactionKey => _state;

    public void EnsureCanCommit(int completingParticipants)
    {
        if (_completed) return;
        if (_state.Finished)
            throw new InvalidOperationException("The owning transaction has already ended.");
        if (_state.RollbackOnly)
            throw new InvalidOperationException("A nested transaction failed; the transaction must be rolled back.");
        if (_owner && _state.Participants != completingParticipants)
            throw new InvalidOperationException("Complete nested transaction scopes before committing their owner.");
    }

    public async Task CommitAsync(CancellationToken token)
    {
        if (_completed) return;
        token.ThrowIfCancellationRequested();
        if (_state.Finished)
            throw new InvalidOperationException("The owning transaction has already ended.");
        if (!_owner)
        {
            CompleteParticipant();
            return;
        }
        if (_state.Participants != 1)
            throw new InvalidOperationException("Complete nested transaction scopes before committing their owner.");
        if (_state.RollbackOnly)
        {
            await RollbackAsync();
            throw new InvalidOperationException("A nested transaction failed; the transaction was rolled back.");
        }
        await _ado.CommitTranAsync();
        FinishOwner();
    }

    public async Task RollbackAsync()
    {
        if (_completed) return;
        if (_state.Finished)
        {
            CompleteParticipant();
            return;
        }
        _state.RollbackOnly = true;
        if (!_owner)
        {
            CompleteParticipant();
            return;
        }
        var transaction = _ado.Transaction;
        try
        {
            // Closing a provider connection already ends its transaction. Calling
            // Rollback on that completed handle masks the original commit failure.
            if (transaction?.Connection?.State == System.Data.ConnectionState.Open)
                await _ado.RollbackTranAsync();
        }
        finally
        {
            try
            {
                // SqlSugar can leave Transaction assigned when provider rollback fails.
                // Detach it before DI disposes the client or another operation begins.
                if (ReferenceEquals(_ado.Transaction, transaction)) _ado.Transaction = null;
                transaction?.Dispose();
            }
            finally { FinishOwner(); }
        }
    }

    private void CompleteParticipant()
    {
        _completed = true;
        _state.Participants--;
    }

    private void FinishOwner()
    {
        _state.Finished = true;
        States.Remove(_ado);
        CompleteParticipant();
    }
}

internal interface IUnitOfWorkParticipantFactory
{
    IUnitOfWork CreateParticipant();
}

internal interface ITransactionCommitGuard
{
    object? TransactionKey { get; }
    void EnsureCanCommit(int completingParticipants);
}

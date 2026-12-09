namespace ACLPlugins.Data
{
    internal class TransactionScopeWrapper : ITransactionScope
    {
        private readonly List<IUnitOfWork> _uows;
        private readonly IDisposable? _context;
        private bool _isCommitted;
        private bool _isDisposed;

        public TransactionScopeWrapper(List<IUnitOfWork> uows, IDisposable? context = null)
            => (_uows, _context) = (uows, context);

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_isCommitted) return;
            cancellationToken.ThrowIfCancellationRequested();
            // Validate every connection before committing any of them. Participants
            // in this scope may share a connection; unfinished child scopes may not.
            foreach (var group in _uows.OfType<ITransactionCommitGuard>().GroupBy(x => x.TransactionKey))
                foreach (var guard in group) guard.EnsureCanCommit(group.Count());
            // Remove successful participants so a later connection failure cannot
            // roll back an enclosing participation through a reused UoW service.
            while (_uows.Count > 0)
            {
                await _uows[^1].CommitTransactionAsync(cancellationToken);
                _uows.RemoveAt(_uows.Count - 1);
            }
            _isCommitted = true;
        }

        public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

        public async ValueTask DisposeAsync()
        {
            if (_isDisposed) return;
            _isDisposed = true;
            List<Exception>? errors = null;
            try
            {
                for (int i = _uows.Count - 1; i >= 0; i--)
                {
                    try { await _uows[i].RollbackTransactionAsync(); }
                    catch (Exception ex) { (errors ??= new()).Add(ex); }
                }
            }
            finally { _context?.Dispose(); }
            if (errors != null) throw new AggregateException("Transaction cleanup failed.", errors);
        }
    }
}

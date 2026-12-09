namespace ACLPlugins.Core.Foundation.FileStorage
{
    /// <summary>
    /// 兼容旧的直接注入 IFileStore 的调用方；内部委托给 IFileStoreRegistry 的默认存储档案。
    /// </summary>
    public sealed class SwitchingFileStore : IFileStore, IDisposable
    {
        private readonly IFileStoreRegistry _registry;
        private readonly bool _ownsRegistry;

        public SwitchingFileStore(IFileStoreRegistry registry)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _ownsRegistry = false;
        }

        public SwitchingFileStore(
            IFileStorageSettings settings,
            IEnumerable<IFileStorageProvider> providers,
            IServiceProvider services)
        {
            _registry = new FileStoreRegistry(settings, providers, services);
            _ownsRegistry = true;
        }

        public async Task PutAsync(string storageKey, Stream content, FilePutOptions? options = null, CancellationToken ct = default)
        {
            using var lease = await _registry.AcquireDefaultAsync(ct);
            await lease.Store.PutAsync(storageKey, content, options, ct);
        }

        public async Task<FileStoreEntry?> GetInfoAsync(string storageKey, CancellationToken ct = default)
        {
            using var lease = await _registry.AcquireDefaultAsync(ct);
            return await lease.Store.GetInfoAsync(storageKey, ct);
        }

        public async Task<FileStoreReadResult?> OpenReadAsync(string storageKey, CancellationToken ct = default)
        {
            var lease = await _registry.AcquireDefaultAsync(ct);
            try
            {
                var read = await lease.Store.OpenReadAsync(storageKey, ct);
                if (read == null)
                {
                    lease.Dispose();
                    return null;
                }

                return new FileStoreReadResult(read.Entry, read.Content, async () =>
                {
                    try { await read.DisposeAsync(); }
                    finally { lease.Dispose(); }
                });
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        public async Task DeleteAsync(string storageKey, CancellationToken ct = default)
        {
            using var lease = await _registry.AcquireDefaultAsync(ct);
            await lease.Store.DeleteAsync(storageKey, ct);
        }

        public void Dispose()
        {
            if (_ownsRegistry)
                (_registry as IDisposable)?.Dispose();
        }
    }
}

using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    /// <summary>
    /// 按存储档案路由到对应 IFileStore，使用引用计数租约防止配置热切换打断在途传输。
    /// </summary>
    public sealed class FileStoreRegistry : IFileStoreRegistry, IDisposable
    {
        private readonly IFileStorageSettings _settings;
        private readonly IReadOnlyList<IFileStorageProvider> _providers;
        private readonly IServiceProvider _services;
        private readonly object _gate = new();
        private readonly Dictionary<string, ManagedStore> _cache = new(StringComparer.OrdinalIgnoreCase);
        private bool _disposed;

        public FileStoreRegistry(
            IFileStorageSettings settings,
            IEnumerable<IFileStorageProvider> providers,
            IServiceProvider services)
        {
            _settings = settings;
            _providers = providers.ToList();
            _services = services;
        }

        public async ValueTask<FileStoreLease> AcquireDefaultAsync(CancellationToken ct = default)
        {
            var catalog = await _settings.GetCatalogAsync(ct);
            return AcquireFromCatalog(catalog, catalog.DefaultProfile);
        }

        public async ValueTask<FileStoreLease> AcquireAsync(string? profile, CancellationToken ct = default)
        {
            var catalog = await _settings.GetCatalogAsync(ct);
            var target = string.IsNullOrWhiteSpace(profile) ? catalog.DefaultProfile : profile.Trim();
            return AcquireFromCatalog(catalog, target);
        }

        private FileStoreLease AcquireFromCatalog(FileStorageCatalogSnapshot catalog, string profile)
        {
            IReadOnlyDictionary<string, string?> values;
            if (catalog.Profiles.TryGetValue(profile, out var configured))
            {
                values = configured;
            }
            else if (string.Equals(profile, "Local", StringComparison.OrdinalIgnoreCase))
            {
                values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Provider"] = "Local",
                    ["LocalRoot"] = FileStorageOptions.DefaultLocalRoot
                };
            }
            else
            {
                throw new InvalidRequestException("未找到存储配置档案：{0}。", profile);
            }

            var providerKey = FileStorageValues.Get(values, "Provider") ?? profile;
            var provider = _providers.FirstOrDefault(p => p.Key.Equals(providerKey, StringComparison.OrdinalIgnoreCase));
            if (provider == null)
                throw new InvalidRequestException("存储提供者（{0}）未安装或未启用。", providerKey);

            var fingerprint = Fingerprint(values);
            ManagedStore? retired = null;
            ManagedStore current;

            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_cache.TryGetValue(profile, out var existing) && existing.Fingerprint == fingerprint)
                {
                    current = existing;
                }
                else
                {
                    provider.Validate(values);
                    var store = provider.Create(values, _services);
                    current = new ManagedStore(fingerprint, store);
                    if (existing != null)
                        retired = existing;
                    _cache[profile] = current;
                }

                current.AddRef();
            }

            retired?.Retire();
            return new FileStoreLease(profile, current.Store, current.Release);
        }

        public void Dispose()
        {
            List<ManagedStore> snapshot;
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                snapshot = _cache.Values.ToList();
                _cache.Clear();
            }

            foreach (var item in snapshot)
                item.Retire();
        }

        private static string Fingerprint(IReadOnlyDictionary<string, string?> values)
            => string.Join('|', values
                .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => $"{pair.Key}={pair.Value}"));

        private sealed class ManagedStore
        {
            private int _refs;
            private int _retired;
            private int _disposed;

            public ManagedStore(string fingerprint, IFileStore store)
            {
                Fingerprint = fingerprint;
                Store = store;
            }

            public string Fingerprint { get; }
            public IFileStore Store { get; }

            public void AddRef() => Interlocked.Increment(ref _refs);

            public void Release()
            {
                if (Interlocked.Decrement(ref _refs) == 0 && Volatile.Read(ref _retired) == 1)
                    TryDispose();
            }

            public void Retire()
            {
                Volatile.Write(ref _retired, 1);
                if (Volatile.Read(ref _refs) == 0)
                    TryDispose();
            }

            private void TryDispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                    (Store as IDisposable)?.Dispose();
            }
        }
    }
}

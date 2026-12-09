namespace ACLPlugins.Abstractions.FileStorage
{
    /// <summary>
    /// 按存储配置档案路由到对应 IFileStore。
    /// </summary>
    public interface IFileStoreRegistry
    {
        ValueTask<FileStoreLease> AcquireDefaultAsync(CancellationToken ct = default);
        ValueTask<FileStoreLease> AcquireAsync(string? profile, CancellationToken ct = default);
    }

    /// <summary>
    /// 存储实例租约。释放后归还引用计数，避免配置热切换打断在途传输。
    /// </summary>
    public sealed class FileStoreLease : IDisposable
    {
        private Action? _onRelease;

        public FileStoreLease(string profile, IFileStore store, Action? onRelease = null)
        {
            Profile = profile;
            Store = store ?? throw new ArgumentNullException(nameof(store));
            _onRelease = onRelease;
        }

        public string Profile { get; }
        public IFileStore Store { get; }

        public void Dispose()
        {
            var release = Interlocked.Exchange(ref _onRelease, null);
            release?.Invoke();
        }
    }

    public sealed record FileStorageTestResult(bool Ok, string Message);
}

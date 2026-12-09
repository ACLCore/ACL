namespace ACLPlugins.Abstractions.FileStorage
{
    public sealed record FileStoreEntry(
        string Key,
        long Length,
        DateTimeOffset? LastModified = null,
        string? ETag = null);

    public sealed record FilePutOptions(
        string? ContentType = null,
        long? ContentLength = null,
        bool Overwrite = false);

    public sealed record FileStoreListPage(
        IReadOnlyList<FileStoreEntry> Files,
        IReadOnlyList<string> Directories,
        string? ContinuationToken = null);

    /// <summary>
    /// 封装读取流与底层连接/响应的释放动作，调用方只需 using 释放本对象。
    /// </summary>
    public sealed class FileStoreReadResult : IAsyncDisposable, IDisposable
    {
        private readonly Func<ValueTask>? _onDisposeAsync;
        private int _disposed;

        public FileStoreReadResult(FileStoreEntry entry, Stream content, Func<ValueTask>? onDisposeAsync = null)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            Content = content ?? throw new ArgumentNullException(nameof(content));
            _onDisposeAsync = onDisposeAsync;
        }

        public FileStoreEntry Entry { get; }
        public Stream Content { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;
            Content.Dispose();
            if (_onDisposeAsync != null)
                _onDisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;
            await Content.DisposeAsync();
            if (_onDisposeAsync != null)
                await _onDisposeAsync();
        }
    }
}

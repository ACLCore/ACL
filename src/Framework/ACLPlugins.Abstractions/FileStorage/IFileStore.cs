namespace ACLPlugins.Abstractions.FileStorage
{
    /// <summary>
    /// 文件存储核心契约。按规范化的虚拟存储键读写，不暴露底层物理路径。
    /// </summary>
    public interface IFileStore
    {
        Task PutAsync(string storageKey, Stream content, FilePutOptions? options = null, CancellationToken ct = default);
        Task<FileStoreEntry?> GetInfoAsync(string storageKey, CancellationToken ct = default);
        Task<FileStoreReadResult?> OpenReadAsync(string storageKey, CancellationToken ct = default);
        Task DeleteAsync(string storageKey, CancellationToken ct = default);
    }

    public static class FileStoreExtensions
    {
        public static Task PutAsync(this IFileStore store, string storageKey, Stream content, CancellationToken ct = default)
            => store.PutAsync(storageKey, content, null, ct);

        public static async Task<bool> ExistsAsync(this IFileStore store, string storageKey, CancellationToken ct = default)
            => await store.GetInfoAsync(storageKey, ct) != null;

        public static async Task CopyToAsync(this IFileStore store, string storageKey, Stream destination, CancellationToken ct = default)
        {
            await using var read = await store.OpenReadAsync(storageKey, ct)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException("文件不存在：{0}", storageKey);
            await read.Content.CopyToAsync(destination, ct);
        }
    }
}

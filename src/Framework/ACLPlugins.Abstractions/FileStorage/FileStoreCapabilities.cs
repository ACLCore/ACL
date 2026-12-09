namespace ACLPlugins.Abstractions.FileStorage
{
    /// <summary>
    /// 可选能力：按前缀分页浏览文件和子目录（仅用于运维浏览、孤儿清理与迁移校验）。
    /// </summary>
    public interface IBrowsableFileStore
    {
        Task<FileStoreListPage> ListAsync(
            string? prefix = null,
            string? continuationToken = null,
            int pageSize = 200,
            CancellationToken ct = default);
    }

    /// <summary>
    /// 可选能力：生成短时效预签名下载链接。
    /// </summary>
    public interface IDirectDownloadFileStore
    {
        Task<Uri?> GetDownloadUrlAsync(
            string storageKey,
            string fileName,
            TimeSpan ttl,
            CancellationToken ct = default);
    }
}

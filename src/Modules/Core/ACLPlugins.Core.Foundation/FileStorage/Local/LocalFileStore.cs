using Microsoft.AspNetCore.Hosting;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    public sealed class LocalFileStore : IFileStore, IBrowsableFileStore
    {
        private readonly string _root;
        private readonly string _rootPrefix;

        public LocalFileStore(IWebHostEnvironment env, FileStorageOptions options)
            : this(ResolveRoot(env, options.LocalRoot))
        {
        }

        private static string ResolveRoot(IWebHostEnvironment env, string? localRoot)
        {
            var root = string.IsNullOrWhiteSpace(localRoot) ? FileStorageOptions.DefaultLocalRoot : localRoot.Trim();
            return Path.IsPathRooted(root) ? Path.GetFullPath(root) : Path.GetFullPath(Path.Combine(env.ContentRootPath, root));
        }

        public LocalFileStore(string root)
        {
            if (string.IsNullOrWhiteSpace(root))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("本地存储根目录不能为空。");
            _root = Path.GetFullPath(root);
            _rootPrefix = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
        }

        public async Task PutAsync(string storageKey, Stream content, FilePutOptions? options = null, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(content);
            var normalized = StorageKeyPath.Normalize(storageKey);
            var full = MapNormalized(normalized);
            var overwrite = options?.Overwrite ?? false;

            if (!overwrite && File.Exists(full))
                throw new ACLPlugins.Abstractions.Routing.ConflictException("文件已存在：{0}", normalized);

            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var tempFile = Path.Combine(dir!, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
            try
            {
                await using (var output = new FileStream(tempFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    await content.CopyToAsync(output, ct);
                    await output.FlushAsync(ct);
                }

                File.Move(tempFile, full, overwrite);
            }
            catch
            {
                TryDeleteQuietly(tempFile);
                throw;
            }
        }

        public Task<FileStoreEntry?> GetInfoAsync(string storageKey, CancellationToken ct = default)
        {
            var normalized = StorageKeyPath.Normalize(storageKey);
            var full = MapNormalized(normalized);
            var info = new FileInfo(full);
            if (!info.Exists)
                return Task.FromResult<FileStoreEntry?>(null);

            return Task.FromResult<FileStoreEntry?>(ToEntry(normalized, info));
        }

        public Task<FileStoreReadResult?> OpenReadAsync(string storageKey, CancellationToken ct = default)
        {
            var normalized = StorageKeyPath.Normalize(storageKey);
            var full = MapNormalized(normalized);
            var info = new FileInfo(full);
            if (!info.Exists)
                return Task.FromResult<FileStoreReadResult?>(null);

            try
            {
                var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
                var entry = ToEntry(normalized, info);
                return Task.FromResult<FileStoreReadResult?>(new FileStoreReadResult(entry, stream));
            }
            catch (FileNotFoundException)
            {
                return Task.FromResult<FileStoreReadResult?>(null);
            }
            catch (DirectoryNotFoundException)
            {
                return Task.FromResult<FileStoreReadResult?>(null);
            }
        }

        public Task DeleteAsync(string storageKey, CancellationToken ct = default)
        {
            var normalized = StorageKeyPath.Normalize(storageKey);
            var full = MapNormalized(normalized);
            if (File.Exists(full))
                File.Delete(full);
            return Task.CompletedTask;
        }

        public Task<FileStoreListPage> ListAsync(
            string? prefix = null,
            string? continuationToken = null,
            int pageSize = 200,
            CancellationToken ct = default)
        {
            var normalizedPrefix = StorageKeyPath.NormalizePrefix(prefix);
            var targetDir = string.IsNullOrEmpty(normalizedPrefix)
                ? _root
                : MapNormalized(normalizedPrefix);

            if (!Directory.Exists(targetDir))
                return Task.FromResult(new FileStoreListPage(Array.Empty<FileStoreEntry>(), Array.Empty<string>(), null));

            var size = Math.Clamp(pageSize, 1, 1000);
            var offset = 0;
            if (!string.IsNullOrWhiteSpace(continuationToken) && int.TryParse(continuationToken, out var parsed) && parsed >= 0)
                offset = parsed;

            var entries = new List<(bool IsDir, string VirtualPath, FileInfo? File)>();
            foreach (var dirPath in Directory.EnumerateDirectories(targetDir))
            {
                ct.ThrowIfCancellationRequested();
                var name = Path.GetFileName(dirPath);
                var vpath = string.IsNullOrEmpty(normalizedPrefix) ? name : $"{normalizedPrefix}/{name}";
                entries.Add((true, vpath, null));
            }
            foreach (var filePath in Directory.EnumerateFiles(targetDir))
            {
                ct.ThrowIfCancellationRequested();
                var name = Path.GetFileName(filePath);
                if (name.StartsWith('.') && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                    continue;
                var vpath = string.IsNullOrEmpty(normalizedPrefix) ? name : $"{normalizedPrefix}/{name}";
                entries.Add((false, vpath, new FileInfo(filePath)));
            }

            entries.Sort((a, b) =>
            {
                var cmp = b.IsDir.CompareTo(a.IsDir);
                return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.VirtualPath, b.VirtualPath);
            });

            var dirs = new List<string>();
            var files = new List<FileStoreEntry>();
            var slice = entries.Skip(offset).Take(size).ToList();
            foreach (var item in slice)
            {
                if (item.IsDir)
                    dirs.Add(item.VirtualPath);
                else if (item.File != null && item.File.Exists)
                    files.Add(ToEntry(item.VirtualPath, item.File));
            }

            var nextOffset = offset + slice.Count;
            var nextToken = nextOffset < entries.Count ? nextOffset.ToString() : null;
            return Task.FromResult(new FileStoreListPage(files, dirs, nextToken));
        }

        private string MapNormalized(string normalizedKey)
        {
            var combined = Path.GetFullPath(Path.Combine(_root, normalizedKey.Replace('/', Path.DirectorySeparatorChar)));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!combined.StartsWith(_rootPrefix, comparison))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("存储路径超出根目录范围。");
            return combined;
        }

        private static FileStoreEntry ToEntry(string key, FileInfo info)
            => new(key, info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
                $"\"{info.LastWriteTimeUtc.Ticks:x}-{info.Length:x}\"");

        private static void TryDeleteQuietly(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }
    }
}

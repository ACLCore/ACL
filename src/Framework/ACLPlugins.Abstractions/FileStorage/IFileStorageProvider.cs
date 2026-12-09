namespace ACLPlugins.Abstractions.FileStorage
{
    
    public interface IFileStorageProvider
    {
        /// <summary>写入配置 JSON 的 Provider 值，如 Local、Azure、FastDFS。</summary>
        string Key { get; }

        /// <summary>页面配置下拉显示名。</summary>
        string Label { get; }

        int Order => 100;

        /// <summary>仅本提供商需要的字段。Provider 与单文件上限由平台统一提供。</summary>
        IReadOnlyList<FileStorageField> Fields { get; }

        void Validate(IReadOnlyDictionary<string, string?> values);

        IFileStore Create(IReadOnlyDictionary<string, string?> values, IServiceProvider services);

        /// <summary>校验配置并执行读写删探测，验证存储连通性。</summary>
        async Task<FileStorageTestResult> TestAsync(
            IReadOnlyDictionary<string, string?> values,
            IServiceProvider services,
            CancellationToken ct = default)
        {
            Validate(values);
            var store = Create(values, services);
            try
            {
                var probeKey = $"_health/probe_{Guid.NewGuid():N}.tmp";
                var payload = "acl-storage-probe"u8.ToArray();
                await using (var input = new MemoryStream(payload))
                    await store.PutAsync(probeKey, input, new FilePutOptions("text/plain", payload.Length, Overwrite: true), ct);

                await using (var read = await store.OpenReadAsync(probeKey, ct))
                {
                    if (read == null || read.Entry.Length != payload.Length)
                        return new FileStorageTestResult(false, ACLPlugins.Abstractions.Localization.UiText.T(GetType().Assembly, "连接测试失败：探测文件校验不通过"));
                }

                await store.DeleteAsync(probeKey, ct);
                return new FileStorageTestResult(true, ACLPlugins.Abstractions.Localization.UiText.T(GetType().Assembly, "连接测试成功"));
            }
            finally
            {
                (store as IDisposable)?.Dispose();
            }
        }
    }

    public sealed class FileStorageField
    {
        public string Key { get; init; } = string.Empty;
        public string Label { get; init; } = string.Empty;

        /// <summary>text | password | number | bool</summary>
        public string Editor { get; init; } = "text";

        public string? DefaultValue { get; init; }
    }
}

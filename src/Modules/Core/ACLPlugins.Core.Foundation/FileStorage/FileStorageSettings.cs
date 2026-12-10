using ACLPlugins.Abstractions.PageConfig;
using ACLPlugins.Core.Foundation.Attachments;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    public sealed record FileStorageCatalogSnapshot
    {
        public string DefaultProfile { get; init; } = "Local";
        public long MaxBytes { get; init; } = FileStorageOptions.DefaultMaxBytes;
        public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> Profiles { get; init; }
            = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.OrdinalIgnoreCase);
    }

    public interface IFileStorageSettings
    {
        Task<FileStorageSnapshot> GetAsync(CancellationToken ct = default);

        async Task<FileStorageCatalogSnapshot> GetCatalogAsync(CancellationToken ct = default)
        {
            var single = await GetAsync(ct);
            var profile = string.IsNullOrWhiteSpace(single.Provider) ? "Local" : single.Provider;
            return new FileStorageCatalogSnapshot
            {
                DefaultProfile = profile,
                MaxBytes = single.MaxBytes,
                Profiles = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.OrdinalIgnoreCase)
                {
                    [profile] = single.Values
                }
            };
        }
    }

    public sealed class FileStorageSettings : IFileStorageSettings
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly IConfiguration _configuration;
        private readonly IReadOnlyList<IFileStorageProvider> _providers;
        private readonly FileStorageSecretProtector _protector;

        public FileStorageSettings(
            IServiceScopeFactory scopes,
            IConfiguration configuration,
            IEnumerable<IFileStorageProvider>? providers = null,
            IDataProtectionProvider? dataProtection = null)
        {
            _scopes = scopes;
            _configuration = configuration;
            _providers = providers?.ToList() ?? [];
            _protector = new FileStorageSecretProtector(dataProtection);
        }

        public async Task<FileStorageSnapshot> GetAsync(CancellationToken ct = default)
        {
            var catalog = await GetCatalogAsync(ct);
            var values = catalog.Profiles.TryGetValue(catalog.DefaultProfile, out var p)
                ? p
                : new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["Provider"] = catalog.DefaultProfile };
            return new FileStorageSnapshot
            {
                Provider = FileStorageValues.Get(values, "Provider") ?? catalog.DefaultProfile,
                MaxBytes = catalog.MaxBytes,
                Values = values
            };
        }

        public async Task<FileStorageCatalogSnapshot> GetCatalogAsync(CancellationToken ct = default)
        {
            var profiles = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.OrdinalIgnoreCase);

            // 1) 从 appsettings 读取默认配置
            var fallback = FileStorageValues.FromConfiguration(_configuration);
            var defaultProfile = string.IsNullOrWhiteSpace(fallback.Provider) ? "Local" : fallback.Provider;
            var maxBytes = fallback.MaxBytes;
            profiles[defaultProfile] = UnprotectIfNeeded(fallback.Values);

            using var scope = _scopes.CreateScope();
            var pageConfig = scope.ServiceProvider.GetService<IPageConfigService>();
            if (pageConfig != null)
            {
                using (ACLPlugins.Security.DataAuthContext.LoadAll("读取全站文件存储全局配置"))
                {
                    // 2) 读取主配置（决定默认提供者、单文件上限及已保存的各提供方参数）
                    var mainRaw = await pageConfig.GetValueAsync(
                        SysAttachmentPageCodes.PageCode,
                        SysAttachmentPageCodes.StorageKey,
                        orgId: ACLPlugins.Security.OrgScope.Global,
                        cancellationToken: ct);
                    if (!string.IsNullOrWhiteSpace(mainRaw) && mainRaw.TrimStart().StartsWith('{'))
                    {
                        var parsed = FileStorageValues.Parse(mainRaw);
                        defaultProfile = string.IsNullOrWhiteSpace(parsed.Provider) ? "Local" : parsed.Provider;
                        maxBytes = parsed.MaxBytes;
                        var unprotectedMain = UnprotectIfNeeded(parsed.Values);
                        profiles[defaultProfile] = unprotectedMain;

                        // 从主配置中同步还原其他已配置过的存储提供方档案，确保切换默认后历史档案仍可读
                        foreach (var provider in _providers)
                        {
                            if (string.Equals(provider.Key, defaultProfile, StringComparison.OrdinalIgnoreCase))
                                continue;
                            var hasAnyField = provider.Fields.Any(f =>
                                !string.IsNullOrWhiteSpace(FileStorageValues.Get(unprotectedMain, f.Key)));
                            if (!hasAnyField)
                                continue;
                            var map = new Dictionary<string, string?>(unprotectedMain, StringComparer.OrdinalIgnoreCase)
                            {
                                ["Provider"] = provider.Key
                            };
                            profiles[provider.Key] = map;
                        }
                    }

                    // 3) 读取各存储提供方独立页面配置项（Storage.{ProviderKey}），支持切换默认后历史附件继续可读
                    foreach (var provider in _providers)
                    {
                        var key = SysAttachmentPageCodes.ProviderStorageKey(provider.Key);
                        var raw = await pageConfig.GetValueAsync(
                            SysAttachmentPageCodes.PageCode,
                            key,
                            orgId: ACLPlugins.Security.OrgScope.Global,
                            cancellationToken: ct);
                        if (string.IsNullOrWhiteSpace(raw) || !raw.TrimStart().StartsWith('{'))
                            continue;

                        var parsed = FileStorageValues.Parse(raw);
                        var map = new Dictionary<string, string?>(UnprotectIfNeeded(parsed.Values), StringComparer.OrdinalIgnoreCase)
                        {
                            ["Provider"] = provider.Key
                        };
                        profiles[provider.Key] = map;
                    }
                }
            }

            // 保证始终存在 Local 存储配置，避免切换默认存储后旧的本地附件无法读取
            if (!profiles.ContainsKey("Local"))
            {
                profiles["Local"] = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Provider"] = "Local",
                    ["LocalRoot"] = FileStorageValues.Get(fallback.Values, "LocalRoot") ?? FileStorageOptions.DefaultLocalRoot
                };
            }

            return new FileStorageCatalogSnapshot
            {
                DefaultProfile = defaultProfile,
                MaxBytes = maxBytes,
                Profiles = profiles
            };
        }

        private IReadOnlyDictionary<string, string?> UnprotectIfNeeded(IReadOnlyDictionary<string, string?> values)
            => _providers.Count == 0 ? values : _protector.UnprotectValues(values, _providers);
    }
}

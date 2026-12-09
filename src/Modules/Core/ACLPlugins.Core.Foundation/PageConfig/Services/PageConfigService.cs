using ACLPlugins.Security;
using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.PageConfig;
using ACLPlugins.Core.Foundation.CodeRule.Services;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.Data;
using Microsoft.Extensions.Caching.Memory;
using PageConfigEntity = ACL.SharedEntities.PageConfig.PageConfig;

namespace ACLPlugins.Core.Foundation.PageConfig.Services
{
    /// <summary>
    /// 页面业务配置核心实现：仓储读写 + IMemoryCache 热路径 + 工厂组织覆盖回退 + CodeRule 发号联动。
    /// </summary>
    public sealed class PageConfigService : IPageConfigService
    {
        public const string CacheKeyPrefix = "acl_page_cfg";
        private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly IRepository<PageConfigEntity> _repository;
        private readonly IMemoryCache _memoryCache;
        private readonly CodeRuleService _codeRuleService;
        private readonly IRepository<ACL.SharedEntities.CodeRule> _codeRuleRepository;
        private readonly PageConfigVersionStore _versions;

        public PageConfigService(
            IRepository<PageConfigEntity> repository,
            IMemoryCache memoryCache,
            CodeRuleService codeRuleService,
            IRepository<ACL.SharedEntities.CodeRule> codeRuleRepository)
            : this(repository, memoryCache, codeRuleService, codeRuleRepository,
                PageConfigVersionStore.ForCache(memoryCache ?? throw new ArgumentNullException(nameof(memoryCache))))
        {
        }

        /// <summary>DI 用：版本表是进程级单例 <see cref="PageConfigVersionStore"/>。</summary>
        public PageConfigService(
            IRepository<PageConfigEntity> repository,
            IMemoryCache memoryCache,
            CodeRuleService codeRuleService,
            IRepository<ACL.SharedEntities.CodeRule> codeRuleRepository,
            PageConfigVersionStore versions)
        {
            _versions = versions ?? throw new ArgumentNullException(nameof(versions));
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
            _memoryCache = memoryCache ?? throw new ArgumentNullException(nameof(memoryCache));
            _codeRuleService = codeRuleService ?? throw new ArgumentNullException(nameof(codeRuleService));
            _codeRuleRepository = codeRuleRepository ?? throw new ArgumentNullException(nameof(codeRuleRepository));
        }

        public static string BuildCacheKey(string? orgId, string pageCode, string configKey)
            => $"{CacheKeyPrefix}:{NormalizeOrgId(orgId)}:{pageCode}:{configKey}";

        public async Task<bool> IsEnabledAsync(
            string pageCode,
            string configKey,
            bool defaultValue = false,
            string? orgId = null,
            CancellationToken cancellationToken = default)
        {
            var raw = await ResolveRawAsync(pageCode, configKey, orgId, cancellationToken);
            if (string.IsNullOrWhiteSpace(raw))
                return defaultValue;

            if (bool.TryParse(raw, out var flag))
                return flag;

            if (raw is "1" or "yes" or "YES" or "Yes" or "Y" or "y")
                return true;
            if (raw is "0" or "no" or "NO" or "No" or "N" or "n")
                return false;

            return defaultValue;
        }

        public async Task<long?> GetNumberRuleIdAsync(
            string pageCode,
            string configKey = "OrderNoRule",
            string? orgId = null,
            CancellationToken cancellationToken = default)
        {
            var raw = await ResolveRawAsync(pageCode, configKey, orgId, cancellationToken);
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0)
                return id;

            // ConfigValue 也可能存规则 Code：回查 Id
            var rules = await _codeRuleRepository.GetListAsync(r => r.Code == raw, cancellationToken);
            return rules.FirstOrDefault()?.Id;
        }

        public Task<string> GenerateNoAsync(
            string pageCode,
            string configKey = "OrderNoRule",
            string? orgId = null,
            CancellationToken cancellationToken = default)
            => GenerateNoCoreAsync(null, pageCode, configKey, orgId, cancellationToken);

        public Task<string> GenerateNoForEntityAsync(
            object entity,
            string pageCode,
            string configKey = "OrderNoRule",
            string? orgId = null,
            CancellationToken cancellationToken = default)
            => GenerateNoCoreAsync(entity, pageCode, configKey, orgId, cancellationToken);

        private async Task<string> GenerateNoCoreAsync(
            object? entity,
            string pageCode,
            string configKey,
            string? orgId,
            CancellationToken cancellationToken)
        {
            var ruleCode = await ResolveRuleCodeAsync(pageCode, configKey, orgId, required: true, cancellationToken);
            var code = await _codeRuleService.GenerateCodeAsync(ruleCode!, entity: entity, orgId: orgId);
            if (string.IsNullOrEmpty(code))
            {
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                    $"编码规则【{ruleCode}】未能生成单号，请检查规则明细配置。");
            }

            return code;
        }

        public async Task<TValue?> GetConfigAsync<TValue>(
            string pageCode,
            string configKey,
            string? orgId = null,
            CancellationToken cancellationToken = default)
            where TValue : class, new()
        {
            var raw = await ResolveRawAsync(pageCode, configKey, orgId, cancellationToken);
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            if (typeof(TValue) == typeof(string))
                return (TValue)(object)raw;

            try
            {
                var parsed = JsonSerializer.Deserialize<TValue>(raw, JsonOptions);
                return parsed;
            }
            catch (JsonException)
            {
                // 非 JSON 标量：无法映射到复杂 POCO 时返回 null
                return null;
            }
        }

        public async Task<string?> GetValueAsync(
            string pageCode,
            string configKey,
            string? defaultValue = null,
            string? orgId = null,
            CancellationToken cancellationToken = default)
        {
            return FirstNonEmpty(await ResolveRawAsync(pageCode, configKey, orgId, cancellationToken), defaultValue);
        }

        public async Task SaveConfigAsync(
            string pageCode,
            string configKey,
            string configValue,
            string? operatorUser = null,
            string? orgId = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(pageCode))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("pageCode 不能为空");
            if (string.IsNullOrWhiteSpace(configKey))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("configKey 不能为空");
            EnsureRegisteredPage(pageCode);
            var def = ResolveRegistryDefinition(pageCode, configKey)
                ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"页面 {pageCode} 未声明配置项 {configKey}");

            var normalizedOrgId = NormalizeOrgId(orgId);
            var existing = await LoadExactAsync(pageCode, configKey, normalizedOrgId, useCache: false, cancellationToken);

            var now = DateTime.UtcNow;
            var user = operatorUser ?? string.Empty;

            if (existing != null)
            {
                existing.ConfigValue = configValue;
                existing.UpdatedAt = now;
                existing.UpdatedBy = user;
                await _repository.UpdateAsync(existing, cancellationToken);
            }
            else
            {
                var entity = new PageConfigEntity
                {
                    OrgId = normalizedOrgId,
                    PageCode = pageCode,
                    ConfigKey = configKey,
                    ConfigName = PageConfigSummary.DisplayName(def),
                    ConfigType = def.ConfigType ?? string.Empty,
                    ConfigValue = configValue,
                    Description = def.Description,
                    IsActive = true,
                    CreatedAt = now,
                    CreatedBy = user,
                    UpdatedAt = now,
                    UpdatedBy = user
                };
                await _repository.InsertAsync(entity, cancellationToken);
            }

            // 页面版本号加一：所有读者（任意组织、任意读者范围）缓存的该页配置下一次读取即失效（主线评审 #3 裁定）
            BumpPageVersion(pageCode);
            _memoryCache.Remove(ReaderCacheKey(normalizedOrgId, pageCode, configKey));
        }

        private long GetPageVersion(string pageCode) => _versions.Get(pageCode);

        private void BumpPageVersion(string pageCode) => _versions.Bump(pageCode);

        /// <summary>
        /// pageCode 只能是 PageConfigRegistry 里注册过的值：读、写入口在查库、建版本之前都先调这里，
        /// 未注册直接拒绝（InvalidRequestException → INVALID_REQUEST），版本表因此不会无限增长。
        /// </summary>
        private static void EnsureRegisteredPage(string pageCode)
        {
            if (!PageConfigRegistry.IsRegistered(pageCode))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"页面 {pageCode} 未注册页面配置");
        }

        private string? EffectiveReadOrg(string? requested)
        {
            var reader = (_repository as IReadScopeSource)?.ReaderOrgId;
            return reader ?? requested;
        }

        /// <summary>系统会话读到的是未过滤结果，用 <see cref="BuildCacheKey"/>；用户会话的键再带上读者范围。</summary>
        private string ReaderCacheKey(string? orgId, string pageCode, string configKey)
        {
            var key = BuildCacheKey(orgId, pageCode, configKey);
            var reader = (_repository as IReadScopeSource)?.ReadScopeKey;
            return string.IsNullOrEmpty(reader) ? key : $"{key}@{reader}";
        }

        /// <summary>
        /// 工厂覆盖：优先当前 orgId，未配置则回退 OrgId 为空的全局默认。
        /// </summary>
        private async Task<PageConfigEntity?> ResolveEntityAsync(
            string pageCode,
            string configKey,
            string? orgId,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(pageCode))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("pageCode 不能为空");
            if (string.IsNullOrWhiteSpace(configKey))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("configKey 不能为空");
            EnsureRegisteredPage(pageCode);

            // 用户会话只能解析自己组织的覆盖值：参数 orgId 只有系统会话才算数（主线评审 #3）
            var normalizedOrgId = NormalizeOrgId(EffectiveReadOrg(orgId));

            if (normalizedOrgId != OrgScope.Global)
            {
                var orgSpecific = await LoadExactAsync(pageCode, configKey, normalizedOrgId, useCache: true, cancellationToken);
                if (orgSpecific != null && orgSpecific.IsActive)
                    return orgSpecific;
            }

            var global = await LoadExactAsync(pageCode, configKey, orgId: OrgScope.Global, useCache: true, cancellationToken);
            if (global != null && global.IsActive)
                return global;

            return null;
        }

        /// <summary>库里只存覆盖值：组织 → 全局 → PageView 声明的默认值。</summary>
        private async Task<string?> ResolveRawAsync(
            string pageCode,
            string configKey,
            string? orgId,
            CancellationToken cancellationToken)
        {
            var entity = await ResolveEntityAsync(pageCode, configKey, orgId, cancellationToken);
            return FirstNonEmpty(entity?.ConfigValue, ResolveRegistryDefault(pageCode, configKey));
        }

        private async Task<PageConfigEntity?> LoadExactAsync(
            string pageCode,
            string configKey,
            string orgId,
            bool useCache,
            CancellationToken cancellationToken)
        {
            // 仓储按读者过滤，结果因人而异：键里带读者范围，只缓存“这个读者过滤后”的结果（主线评审 #3）
            var cacheKey = ReaderCacheKey(orgId, pageCode, configKey);

            // 先取版本再查库：查库期间若有保存，写入的是旧版本号，下一次读取仍会重查
            var version = GetPageVersion(pageCode);

            if (useCache && _memoryCache.TryGetValue(cacheKey, out CacheEntry? cached) && cached != null
                && cached.Version == version)
                return cached.Entity;

            var list = await _repository.GetListAsync(
                x => x.PageCode == pageCode && x.ConfigKey == configKey && x.OrgId == orgId,
                cancellationToken);
            var entity = list.FirstOrDefault();

            if (useCache)
            {
                _memoryCache.Set(
                    cacheKey,
                    new CacheEntry(entity, version),
                    new MemoryCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = CacheTtl
                    });
            }

            return entity;
        }

        private async Task<string?> ResolveRuleCodeAsync(
            string pageCode,
            string configKey,
            string? orgId,
            bool required,
            CancellationToken cancellationToken)
        {
            var raw = await ResolveRawAsync(pageCode, configKey, orgId, cancellationToken);
            if (string.IsNullOrWhiteSpace(raw))
            {
                if (required)
                {
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                        $"未配置【{pageCode}/{configKey}】单号生成规则，请检查页面配置项。");
                }

                return null;
            }

            if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ruleId) && ruleId > 0)
            {
                var rule = await _codeRuleRepository.FindAsync(ruleId, cancellationToken);
                if (rule == null || string.IsNullOrWhiteSpace(rule.Code))
                {
                    if (required)
                    {
                        throw new ACLPlugins.Abstractions.Routing.NotFoundException(
                            $"页面【{pageCode}】绑定的编码规则不存在或无效。");
                    }

                    return null;
                }

                return rule.Code;
            }

            return raw;
        }

        private static string NormalizeOrgId(string? orgId) => OrgScope.OrGlobal(orgId);

        private static string? FirstNonEmpty(params string?[] values)
            => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        private static string? ResolveRegistryDefault(string pageCode, string configKey)
            => ResolveRegistryDefinition(pageCode, configKey)?.DefaultValue;

        private static PageConfigDefinition? ResolveRegistryDefinition(string pageCode, string configKey)
        {
            if (string.IsNullOrWhiteSpace(pageCode) || string.IsNullOrWhiteSpace(configKey))
                return null;
            return PageConfigRegistry.GetDefinitions(pageCode)
                .FirstOrDefault(d => string.Equals(d.ConfigKey, configKey, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>缓存槽位：允许缓存「未找到」以避免穿透。</summary>
        private sealed class CacheEntry
        {
            public CacheEntry(PageConfigEntity? entity, long version)
            {
                Entity = entity;
                Version = version;
            }

            public PageConfigEntity? Entity { get; }
            public long Version { get; }
        }
    }
}

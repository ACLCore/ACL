using System.Text.Json.Nodes;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Settings;
using ACLPlugins.Data;
using Microsoft.Extensions.Caching.Memory;
using SqlSugar;

namespace ACLPlugins.Core.Content.Settings
{
    /// <summary>
    /// 系统设置存在 SYS_CONTENT_DOCUMENT（DocumentType = SiteSettings），每一节一行，键是节名。
    /// 全部节缓存成一份，带上各行的 (Id, ETag) 作版本。每次读先只查版本，和缓存一致才用缓存，
    /// 所以任何节点写入后，所有节点下一次读就是新值（版本标识校验）。
    /// </summary>
    public sealed class SiteSettingsService : ISiteSettingsService
    {
        public const string DocumentType = "SiteSettings";
        private const string CacheKey = "ACLPlugins.Content.SiteSettings";

        private readonly IRepository<AppDocument> _documents;
        private readonly ISqlSugarClient _db;
        private readonly IMemoryCache _cache;

        public SiteSettingsService(IRepository<AppDocument> documents, ISqlSugarClient db, IMemoryCache cache)
        {
            _documents = documents;
            _db = db;
            _cache = cache;
        }

        public async Task<T> GetAsync<T>() where T : class, new()
        {
            var section = await GetSectionAsync(typeof(T).Name);
            return section == null ? new T() : (ContentJson.ToObject<T>(section) ?? new T());
        }

        public Task UpdateAsync<T>(T settings) where T : class
            => UpdateSectionAsync(typeof(T).Name, settings == null ? null : ContentJson.ToJsonObject(settings, typeof(T)));

        public async Task<JsonObject?> GetSectionAsync(string sectionName)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sectionName);
            var sections = await GetCachedAsync();
            return sections.TryGetValue(sectionName, out var json) ? ContentJson.Parse(json) as JsonObject : null;
        }

        public async Task UpdateSectionAsync(string sectionName, JsonObject? section)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sectionName);

            var row = await FindAsync(sectionName);
            if (section == null)
            {
                if (row != null)
                    await _documents.HardDeleteAsync(row);
            }
            else if (row == null)
            {
                await _documents.InsertAsync(new AppDocument
                {
                    DocumentType = DocumentType,
                    DocumentKey = sectionName,
                    ModuleName = "Content",
                    AssemblyName = "ACLPlugins.Core",
                    DataJson = section.ToJsonString(),
                    UpdatedAt = DateTime.UtcNow
                });
            }
            else
            {
                row.DataJson = section.ToJsonString();
                row.UpdatedAt = DateTime.UtcNow;
                await _documents.UpdateAsync(row);
            }

            _cache.Remove(CacheKey);
        }

        /// <summary>缓存原始 JSON 文本，每次读都解析出新对象，调用方之间不共享可变节点。</summary>
        private async Task<IReadOnlyDictionary<string, string>> GetCachedAsync()
        {
            var version = await ReadVersionAsync();
            if (_cache.TryGetValue(CacheKey, out CachedSections? cached) && cached != null && cached.Version == version)
                return cached.Sections;

            var rows = await _documents.GetListAsync(d => d.DocumentType == DocumentType);
            var sections = rows.ToDictionary(r => r.DocumentKey, r => r.DataJson, StringComparer.Ordinal);
            _cache.Set(CacheKey, new CachedSections(Version(rows.Select(r => (r.Id, r.ETag))), sections));
            return sections;
        }

        /// <summary>只查 Id 和 ETag：新增换 Id，修改 ETag 加一，删除少一行，三种写入都会改变版本。</summary>
        private async Task<string> ReadVersionAsync()
        {
            var stamps = await _db.Queryable<AppDocument>()
                .Where(d => d.DocumentType == DocumentType)
                .Select(d => new { d.Id, d.ETag })
                .ToListAsync();
            return Version(stamps.Select(x => (x.Id, x.ETag)));
        }

        private static string Version(IEnumerable<(long Id, string ETag)> stamps)
            => string.Join(",", stamps.OrderBy(x => x.Id).Select(x => x.Id + ":" + x.ETag));

        private sealed record CachedSections(string Version, IReadOnlyDictionary<string, string> Sections);

        private async Task<AppDocument?> FindAsync(string sectionName)
        {
            var rows = await _documents.GetListAsync(d => d.DocumentType == DocumentType && d.DocumentKey == sectionName);
            return rows.Count > 0 ? rows[0] : null;
        }
    }
}

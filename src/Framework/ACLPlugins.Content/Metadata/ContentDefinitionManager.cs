using System.Text.Json.Nodes;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Metadata.Records;
using Microsoft.Extensions.Caching.Memory;

namespace ACLPlugins.Core.Content.Metadata
{
    /// <summary>
    /// 把定义文档构建成不可变定义对象并缓存；缓存按文档 ETag 校验，定义一改（本进程或别的进程）下一次读就重建。
    /// Get* 走缓存，Load* 直接读文档，Store*/Delete* 改文档后清缓存。
    /// </summary>
    public sealed class ContentDefinitionManager : IContentDefinitionManager
    {
        internal const string CacheKey = "ACLPlugins.Content.Definitions";

        private readonly IContentDefinitionStore _store;
        private readonly IMemoryCache _cache;

        // 一个作用域（一次请求）内只校验一次 ETag，避免同一请求反复查库
        private CachedDefinitions? _scoped;
        private readonly string _cacheScope;
        // 重读窗口按进程缓存实例区分（一个宿主一个），不同宿主/测试互不影响
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IMemoryCache, string> CacheScopes = new();

        public ContentDefinitionManager(IContentDefinitionStore store, IMemoryCache cache)
        {
            _store = store;
            _cache = cache;
            _cacheScope = CacheScopes.GetValue(cache, _ => Guid.NewGuid().ToString("N"));
        }

        public async Task<IReadOnlyList<ContentTypeDefinition>> ListTypeDefinitionsAsync()
        {
            var cached = await GetCachedAsync();
            return cached.Record.ContentTypeDefinitionRecords
                .Select(r => cached.GetType(r.Name)!)
                .ToList();
        }

        public async Task<IReadOnlyList<ContentPartDefinition>> ListPartDefinitionsAsync()
        {
            var cached = await GetCachedAsync();
            return cached.Record.ContentPartDefinitionRecords
                .Select(r => cached.GetPart(r.Name)!)
                .ToList();
        }

        public async Task<ContentTypeDefinition?> GetTypeDefinitionAsync(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var cached = await GetCachedAsync();
            return cached.GetType(name);
        }

        public async Task<ContentPartDefinition?> GetPartDefinitionAsync(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var cached = await GetCachedAsync();
            return cached.GetPart(name);
        }

        public async Task<IReadOnlyList<ContentTypeDefinition>> LoadTypeDefinitionsAsync()
        {
            var document = await _store.LoadAsync();
            var fresh = new CachedDefinitions(document);
            return document.Record.ContentTypeDefinitionRecords.Select(r => fresh.GetType(r.Name)!).ToList();
        }

        public async Task<IReadOnlyList<ContentPartDefinition>> LoadPartDefinitionsAsync()
        {
            var document = await _store.LoadAsync();
            var fresh = new CachedDefinitions(document);
            return document.Record.ContentPartDefinitionRecords.Select(r => fresh.GetPart(r.Name)!).ToList();
        }

        public async Task<ContentTypeDefinition?> LoadTypeDefinitionAsync(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var document = await _store.LoadAsync();
            return new CachedDefinitions(document).GetType(name);
        }

        public async Task<ContentPartDefinition?> LoadPartDefinitionAsync(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var document = await _store.LoadAsync();
            return new CachedDefinitions(document).GetPart(name);
        }

        public async Task StoreTypeDefinitionAsync(ContentTypeDefinition contentTypeDefinition)
        {
            ArgumentNullException.ThrowIfNull(contentTypeDefinition);

            var document = await _store.LoadAsync();
            var record = document.Record;

            var typeRecord = record.ContentTypeDefinitionRecords
                .FirstOrDefault(r => string.Equals(r.Name, contentTypeDefinition.Name, StringComparison.OrdinalIgnoreCase));
            if (typeRecord == null)
            {
                typeRecord = new ContentTypeDefinitionRecord { Name = contentTypeDefinition.Name };
                record.ContentTypeDefinitionRecords.Add(typeRecord);
            }

            Apply(contentTypeDefinition, typeRecord);

            // 类型引用了尚未定义的部件：补一条空部件记录，列表与界面才找得到它
            foreach (var part in contentTypeDefinition.Parts)
            {
                var partName = part.PartDefinition.Name;
                if (!record.ContentPartDefinitionRecords.Any(p => string.Equals(p.Name, partName, StringComparison.OrdinalIgnoreCase)))
                {
                    var partRecord = new ContentPartDefinitionRecord { Name = partName };
                    Apply(part.PartDefinition, partRecord);
                    record.ContentPartDefinitionRecords.Add(partRecord);
                }
            }

            await SaveAsync(document);
        }

        public async Task StorePartDefinitionAsync(ContentPartDefinition contentPartDefinition)
        {
            ArgumentNullException.ThrowIfNull(contentPartDefinition);

            var document = await _store.LoadAsync();
            var record = document.Record;

            var partRecord = record.ContentPartDefinitionRecords
                .FirstOrDefault(r => string.Equals(r.Name, contentPartDefinition.Name, StringComparison.OrdinalIgnoreCase));
            if (partRecord == null)
            {
                partRecord = new ContentPartDefinitionRecord { Name = contentPartDefinition.Name };
                record.ContentPartDefinitionRecords.Add(partRecord);
            }

            Apply(contentPartDefinition, partRecord);
            await SaveAsync(document);
        }

        public async Task DeleteTypeDefinitionAsync(string name)
        {
            var document = await _store.LoadAsync();
            var removed = document.Record.ContentTypeDefinitionRecords
                .RemoveAll(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
                await SaveAsync(document);
        }

        public async Task DeletePartDefinitionAsync(string name)
        {
            var document = await _store.LoadAsync();
            var record = document.Record;

            var removed = record.ContentPartDefinitionRecords
                .RemoveAll(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));

            // 部件没了，所有类型上的挂接也一起摘掉
            foreach (var type in record.ContentTypeDefinitionRecords)
                removed += type.ContentTypePartDefinitionRecords
                    .RemoveAll(p => string.Equals(p.PartName, name, StringComparison.OrdinalIgnoreCase));

            if (removed > 0)
                await SaveAsync(document);
        }

        public Task<string> GetIdentifierAsync() => _store.GetIdentifierAsync();

        /// <summary>同一内容类型两次重读之间至少隔这么久（防止按不存在的字段筛选把每个请求都变成一次查库）。</summary>
        internal static TimeSpan RefreshWindow { get; set; } = TimeSpan.FromSeconds(5);

        private static readonly object RefreshLock = new();
        private static readonly Dictionary<string, (DateTime At, Task<CachedDefinitions> Load)> Refreshes = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 从库里重读定义并替换缓存。按内容类型单飞：窗口内（含正在读的）只读一次，并发请求共用同一次读；
        /// 窗口内再要就直接用那次的结果，不查库。
        /// </summary>
        public async Task<ContentTypeDefinition?> RefreshTypeDefinitionAsync(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var key = _cacheScope + "|" + name;
            Task<CachedDefinitions> load;
            lock (RefreshLock)
            {
                if (Refreshes.TryGetValue(key, out var last) && DateTime.UtcNow - last.At < RefreshWindow)
                    load = last.Load;
                else
                {
                    load = ReloadAsync();
                    Refreshes[key] = (DateTime.UtcNow, load);
                }
            }
            var cached = await load;
            _scoped = cached;
            return cached.GetType(name);
        }

        private async Task<CachedDefinitions> ReloadAsync()
        {
            var cached = new CachedDefinitions(await _store.LoadAsync());
            _cache.Set(CacheKey, cached);
            return cached;
        }

        private async Task SaveAsync(ContentDefinitionDocument document)
        {
            await _store.SaveAsync(document);
            _cache.Remove(CacheKey);
            _scoped = null;
        }

        private async Task<CachedDefinitions> GetCachedAsync()
        {
            if (_scoped != null)
                return _scoped;

            // 本进程保存定义时会清掉缓存，所以缓存里的定义在复核间隔内直接用，不碰库：
            // 一个列表页只剩查数据那一次往返。别的节点改了定义，最多晚一个复核间隔看到。
            if (_cache.TryGetValue(CacheKey, out CachedDefinitions? cached) && cached != null)
            {
                if (DateTime.UtcNow - cached.CheckedAt < RecheckInterval)
                {
                    _scoped = cached;
                    return cached;
                }
                if (string.Equals(cached.Identifier, await _store.GetIdentifierAsync(), StringComparison.Ordinal))
                {
                    cached.CheckedAt = DateTime.UtcNow;
                    _scoped = cached;
                    return cached;
                }
            }

            var document = await _store.LoadAsync();
            cached = new CachedDefinitions(document);
            _cache.Set(CacheKey, cached);
            _scoped = cached;
            return cached;
        }

        private static void Apply(ContentTypeDefinition model, ContentTypeDefinitionRecord record)
        {
            record.Name = model.Name;
            record.DisplayName = model.DisplayName;
            record.Settings = (JsonObject)model.Settings.DeepClone();
            record.ContentTypePartDefinitionRecords = model.Parts.Select(p => new ContentTypePartDefinitionRecord
            {
                Name = p.Name,
                PartName = p.PartDefinition.Name,
                Settings = (JsonObject)p.Settings.DeepClone()
            }).ToList();
        }

        private static void Apply(ContentPartDefinition model, ContentPartDefinitionRecord record)
        {
            record.Name = model.Name;
            record.Settings = (JsonObject)model.Settings.DeepClone();
            record.ContentPartFieldDefinitionRecords = model.Fields.Select(f => new ContentPartFieldDefinitionRecord
            {
                Name = f.Name,
                FieldName = f.FieldDefinition.Name,
                Settings = (JsonObject)f.Settings.DeepClone()
            }).ToList();
        }

        /// <summary>一份文档对应的定义对象集合，按需构建、构建后复用。</summary>
        /// <summary>缓存的定义多久和库里的目录标识复核一次（跨节点改定义的可见延迟上限）。</summary>
        internal static TimeSpan RecheckInterval { get; set; } = TimeSpan.FromSeconds(30);

        private sealed class CachedDefinitions
        {
            public DateTime CheckedAt { get; set; } = DateTime.UtcNow;

            private readonly Dictionary<string, ContentTypeDefinition> _types = new(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, ContentPartDefinition> _parts = new(StringComparer.OrdinalIgnoreCase);
            private readonly object _lock = new();

            public CachedDefinitions(ContentDefinitionDocument document)
            {
                Record = document.Record;
                Identifier = document.Identifier;
            }

            public ContentDefinitionRecord Record { get; }
            public string Identifier { get; }

            public ContentTypeDefinition? GetType(string name)
            {
                lock (_lock)
                {
                    if (_types.TryGetValue(name, out var cached)) return cached;

                    var record = Record.ContentTypeDefinitionRecords
                        .FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (record == null) return null;

                    var built = Build(record);
                    _types[name] = built;
                    return built;
                }
            }

            public ContentPartDefinition? GetPart(string name)
            {
                lock (_lock)
                {
                    return GetPartNoLock(name);
                }
            }

            private ContentPartDefinition? GetPartNoLock(string name)
            {
                if (_parts.TryGetValue(name, out var cached)) return cached;

                var record = Record.ContentPartDefinitionRecords
                    .FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
                if (record == null) return null;

                var built = Build(record);
                _parts[name] = built;
                return built;
            }

            private ContentTypeDefinition Build(ContentTypeDefinitionRecord record)
            {
                var parts = record.ContentTypePartDefinitionRecords.Select(p =>
                {
                    // 类型引用的部件没有独立记录时，当成一个空部件
                    var partDefinition = GetPartNoLock(p.PartName) ?? new ContentPartDefinition(p.PartName);
                    var name = string.IsNullOrWhiteSpace(p.Name) ? p.PartName : p.Name;
                    return new ContentTypePartDefinition(name, partDefinition, Clone(p.Settings));
                });

                return new ContentTypeDefinition(record.Name, record.DisplayName, parts, Clone(record.Settings)) { Id = record.Id };
            }

            private static ContentPartDefinition Build(ContentPartDefinitionRecord record)
            {
                var fields = record.ContentPartFieldDefinitionRecords.Select(f =>
                    new ContentPartFieldDefinition(new ContentFieldDefinition(f.FieldName), f.Name, Clone(f.Settings)) { Id = f.Id });
                return new ContentPartDefinition(record.Name, fields, Clone(record.Settings));
            }

            private static JsonObject? Clone(JsonObject? settings) => settings == null ? null : (JsonObject)settings.DeepClone();
        }
    }
}

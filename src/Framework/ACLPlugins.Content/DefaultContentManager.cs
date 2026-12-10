using Microsoft.Extensions.Logging;
using System.Text.Json.Nodes;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Handlers;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Content
{
    /// <summary>
    /// 内容项操作流程：New 挂载部件、Get 补齐缺失部件、Create/Update 先校验再保存、Remove 删除。
    /// 所有钩子按 IContentHandler 注册顺序依次调用；部件级分发由 <see cref="Handlers.ContentPartHandlerCoordinator"/> 完成。
    /// </summary>
    public sealed class DefaultContentManager : IContentManager
    {
        private readonly IContentDefinitionManager _definitions;
        private readonly IRepository<ContentItemRecord> _records;
        private readonly ISqlSugarClient _db;
        private readonly IUnitOfWorkManager _transactions;
        private readonly IReadOnlyList<IContentHandler> _handlers;
        private readonly ICurrentUserService? _currentUser;

        private readonly ILogger<DefaultContentManager>? _logger;
        private readonly int _listQueryTimeoutSeconds;

        public DefaultContentManager(
            IContentDefinitionManager definitions,
            IRepository<ContentItemRecord> records,
            ISqlSugarClient db,
            IEnumerable<IContentHandler> handlers,
            IUnitOfWorkManager transactions,
            ICurrentUserService? currentUser = null,
            ILogger<DefaultContentManager>? logger = null,
            Microsoft.Extensions.Configuration.IConfiguration? configuration = null)
        {
            _listQueryTimeoutSeconds = ListQueryTimeout.Seconds(configuration);
            _logger = logger;
            _definitions = definitions;
            _records = records;
            _db = db;
            _transactions = transactions;
            _handlers = handlers.ToList();
            _currentUser = currentUser;
        }

        public async Task<ContentItem> NewAsync(string contentType)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

            var definition = await _definitions.GetTypeDefinitionAsync(contentType);
            var item = new ContentItem
            {
                ContentType = definition?.Name ?? contentType,
            };
            Scope.StampNew(null, null, (org, enterprise) => (item.OrgId, item.EnterpriseId) = (org, enterprise));

            var activating = new ActivatingContentContext(item, definition);
            foreach (var h in _handlers) await h.ActivatingAsync(activating);

            var activated = new ActivatedContentContext(item);
            foreach (var h in _handlers) await h.ActivatedAsync(activated);

            var initializing = new InitializingContentContext(item);
            foreach (var h in _handlers) await h.InitializingAsync(initializing);
            foreach (var h in _handlers) await h.InitializedAsync(initializing);

            return item;
        }

        public async Task<ContentItem?> GetAsync(string contentType, string code, string? orgId = null, string? enterpriseId = null)
        {
            if (string.IsNullOrWhiteSpace(contentType) || string.IsNullOrWhiteSpace(code))
                return null;

            var definition = await _definitions.GetTypeDefinitionAsync(contentType);
            var canonicalType = definition?.Name ?? contentType;
            var rows = await Query(orgId, enterpriseId)
                .Where(r => r.ContentType == canonicalType && r.Code == code)
                .ToListAsync();

            // 同一编码本组织/本企业行与全局行都有时，取更具体的那一行
            var row = rows
                .OrderBy(r => IHasOrg.IsGlobal(r.OrgId) ? 1 : 0)
                .ThenBy(r => IHasOrg.IsGlobal(r.EnterpriseId) ? 1 : 0)
                .FirstOrDefault();
            return row == null ? null : await LoadAsync(ContentItemMapper.FromRecord(row));
        }

        public async Task<ContentItem?> GetByIdAsync(long id)
        {
            if (id == 0) return null;
            var row = await Query().Where(r => r.Id == id).FirstAsync();
            return row == null ? null : await LoadAsync(ContentItemMapper.FromRecord(row));
        }

        public async Task<IReadOnlyList<ContentItem>> ListAsync(string contentType, string? orgId = null, string? enterpriseId = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

            var definition = await _definitions.GetTypeDefinitionAsync(contentType);
            var canonicalType = definition?.Name ?? contentType;
            var rows = await Query(orgId, enterpriseId)
                .Where(r => r.ContentType == canonicalType)
                .ToListAsync();

            var items = new List<ContentItem>(rows.Count);
            foreach (var row in rows.OrderBy(r => r.Name).ThenBy(r => r.Code))
                items.Add(await LoadAsync(ContentItemMapper.FromRecord(row)));
            return items;
        }

        public async Task<ContentItemPage> ListPageAsync(string contentType, ContentListQuery query, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
            query ??= new ContentListQuery();
            query.Validate();
            var skip = query.NormalizedSkip;
            var take = query.NormalizedTake;

            var filterFields = new List<string>();
            if (!string.IsNullOrWhiteSpace(query.FilterField)) filterFields.Add(query.FilterField!);
            if (query.Filters != null) filterFields.AddRange(query.Filters.Select(f => f.Field).Where(f => !string.IsNullOrWhiteSpace(f)));
            // code、name 是内容行自己的列，不是定义里的字段
            filterFields.RemoveAll(f => string.Equals(f.Trim(), "code", StringComparison.OrdinalIgnoreCase) || string.Equals(f.Trim(), "name", StringComparison.OrdinalIgnoreCase));
            var used = new List<string>(filterFields);
            if (!string.IsNullOrWhiteSpace(query.Sort)) used.Add(query.Sort!);
            var definition = await DefinitionWithFieldIdsAsync(contentType, used, mustExist: filterFields);
            // 没保存过的模型没有内容行（校验拒绝未定义的类型）
            if (ContentIndexTable.For(definition) is not { } table)
                return new ContentItemPage { Total = 0, Items = Array.Empty<ContentItem>() };
            // 条件相同的查询按需新建（页、没有排序值的尾部、总数各用一个）：SqlSugar 的查询对象会被 Where/OrderBy 改掉
            var matches = true;
            ISugarQueryable<ContentIndexRow> Build()
            {
                var rows = Scoped(ContentIndexQuery.From(_db, table), query.OrgId, query.EnterpriseId);
                if (!string.IsNullOrWhiteSpace(query.Code))
                {
                    var code = query.Code.Trim();
                    rows = rows.Where(r => r.Code.Contains(code));
                }
                matches = ContentIndexQuery.TryApply(ref rows, definition, table, query);
                // 参数预算按实际生成的 SQL 算，在任何语句执行前校验（总数单独 COUNT 时也是这套参数）
                if (matches) ContentIndexQuery.EnsureParameterBudget(rows);
                return rows;
            }

            Build();
            if (!matches)
                return new ContentItemPage { Total = 0, Items = Array.Empty<ContentItem>() };

            var (records, total, capped) = await ListQueryTimeout.RunAsync(_db, _listQueryTimeoutSeconds, cancellationToken, async token =>
            {
                var (ids, count, over) = await ContentIndexQuery.PageAsync(Build, definition, table, query, skip, take, token);
                var rows = ids.Count == 0 ? new List<ContentItemRecord>() : await Query().Where(r => ids.Contains(r.Id)).ToListAsync(token);
                var byId = rows.ToDictionary(r => r.Id);
                return (ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList(), count, over);
            });
            return new ContentItemPage
            {
                Total = total,
                TotalCapped = capped,
                Items = records.Select(ContentItemMapper.FromRecord).ToList()
            };
        }

        public async Task<ContentValidateResult> ValidateAsync(ContentItem contentItem)
        {
            ArgumentNullException.ThrowIfNull(contentItem);
            contentItem.ApplyAll();

            var context = new ValidateContentContext(contentItem);
            foreach (var h in _handlers) await h.ValidatingAsync(context);
            foreach (var h in _handlers) await h.ValidatedAsync(context);
            return context.ContentValidateResult;
        }

        public async Task CreateAsync(ContentItem contentItem)
        {
            ArgumentNullException.ThrowIfNull(contentItem);
            if (!contentItem.IsNew)
                throw new InvalidOperationException("内容项已持久化，请用 UpdateAsync。");

            var validation = await ValidateAsync(contentItem);
            if (!validation.Succeeded)
                throw new ContentValidationException(validation);

            var context = new CreateContentContext(contentItem);
            foreach (var h in _handlers) await h.CreatingAsync(context);

            contentItem.ApplyAll();

            var record = new ContentItemRecord();
            ContentItemMapper.ToRecord(contentItem, record);
            // 用户会话：组织/企业一律取会话，客户端传来的值（包括 *）不认；系统会话保留，空的补 *
            Scope.StampNew(contentItem.OrgId, contentItem.EnterpriseId, (org, enterprise) => (record.OrgId, record.EnterpriseId) = (org, enterprise));
            record.DataJson = await FlatJsonAsync(contentItem);
            await InTransactionAsync(async () =>
            {
                await _records.InsertAsync(record);
                await SyncIndexesAsync(record, existing: false, valuesChanged: true);
            });

            contentItem.Id = record.Id;
            CopyAudit(contentItem, record);

            foreach (var h in _handlers) await h.CreatedAsync(context);
        }

        public async Task UpdateAsync(ContentItem contentItem)
        {
            ArgumentNullException.ThrowIfNull(contentItem);
            if (contentItem.IsNew)
                throw new InvalidOperationException("内容项尚未持久化，请用 CreateAsync。");

            var validation = await ValidateAsync(contentItem);
            if (!validation.Succeeded)
                throw new ContentValidationException(validation);

            var context = new UpdateContentContext(contentItem);
            foreach (var h in _handlers) await h.UpdatingAsync(context);

            contentItem.ApplyAll();

            var record = await WritableRecordAsync(contentItem, "update");
            var stored = (record.ETag, record.Code, record.Name, record.DataJson);

            // 调用方拿到的 ETag 才是它看到的版本；仓储用它做乐观并发条件。
            // 没带 ETag 不拿库里的顶上（那等于无条件覆盖别人的修改），直接拒绝
            if (string.IsNullOrEmpty(contentItem.ETag))
                throw OptimisticConcurrencyException.StaleData();
            record.ETag = contentItem.ETag;

            // 类型决定内容项在哪张模型索引表里，插入后不改
            if (!string.Equals(contentItem.ContentType, record.ContentType, StringComparison.Ordinal))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("内容项的类型不能修改。");
            var (org, enterprise) = (record.OrgId, record.EnterpriseId);
            ContentItemMapper.ToRecord(contentItem, record);
            // 组织/企业插入后不改
            record.OrgId = org;
            record.EnterpriseId = enterprise;
            record.DataJson = await FlatJsonAsync(contentItem);

            var valuesChanged = !string.Equals(stored.DataJson, record.DataJson, StringComparison.Ordinal);
            var unchanged = !valuesChanged
                            && string.Equals(stored.Code, record.Code, StringComparison.Ordinal)
                            && string.Equals(stored.Name, record.Name, StringComparison.Ordinal)
                            // 调用方的 ETag 和库里不一致时照常走更新，由乐观并发去报冲突
                            && string.Equals(record.ETag, stored.ETag, StringComparison.Ordinal);
            if (unchanged)
            {
                // 原样保存：不写内容行、不重写索引行，ETag 不变（W01）
                record.ETag = stored.ETag;
                CopyAudit(contentItem, record);
                foreach (var h in _handlers) await h.UpdatedAsync(context);
                return;
            }

            await InTransactionAsync(async () =>
            {
                // 先重写索引行再写内容行：内容行的乐观并发检查失败时，索引行随事务一起回滚。
                await SyncIndexesAsync(record, existing: true, valuesChanged);
                await _records.UpdateAsync(record);
            });

            CopyAudit(contentItem, record);

            foreach (var h in _handlers) await h.UpdatedAsync(context);
        }

        public Task RemoveManyAsync(string contentType, IReadOnlyList<string> codes)
            => InTransactionAsync(async () =>
            {
                foreach (var code in codes)
                {
                    var item = await GetAsync(contentType, code);
                    if (item == null) throw OrgScope.NotFoundOrOutOfScope();
                    await RemoveAsync(item);
                }
            });

        public async Task RemoveAsync(ContentItem contentItem)
        {
            ArgumentNullException.ThrowIfNull(contentItem);
            if (contentItem.IsNew) return;

            var record = await WritableRecordAsync(contentItem, "delete");

            var context = new RemoveContentContext(contentItem);
            foreach (var h in _handlers) await h.RemovingAsync(context);

            // 内容行和它的索引行同一事务删除
            var table = ContentIndexTable.For(await _definitions.GetTypeDefinitionAsync(record.ContentType));
            await InTransactionAsync(async () =>
            {
                await _db.Deleteable<ContentValueRecord>().Where(v => v.ItemId == record.Id).ExecuteCommandAsync();
                if (table != null) await table.DeleteAsync(_db, new[] { record.Id });
                await _records.DeleteAsync(record);
            });

            foreach (var h in _handlers) await h.RemovedAsync(context);
        }

        /// <summary>
        /// 改、删共用：经读管道（只看得到本组织 + 全局）取行，再由 OrgScope 判断能否写。
        /// 不存在与越权对外同一个异常和说法；真实原因只写审计日志。
        /// </summary>
        private async Task<ContentItemRecord> WritableRecordAsync(ContentItem item, string action)
        {
            var scope = Scope;
            var record = await Query().Where(r => r.Id == item.Id).FirstAsync();
            string? reason = null;
            if (record == null) reason = "not found in caller scope";
            else if (scope.IsOutside(record.OrgId, record.EnterpriseId)) reason = $"row org {record.OrgId}/{record.EnterpriseId} not writable";
            if (reason == null) return record!;
            _logger?.LogWarning("Content {Action} rejected: item {Id} ({Type}) by user {User} session org {Org}/{Enterprise}: {Reason}",
                action, item.Id, item.ContentType, _currentUser?.UserId, scope.Org, scope.Enterprise, reason);
            throw OrgScope.NotFoundOrOutOfScope();
        }

        private static void CopyAudit(ContentItem item, ContentItemRecord record)
        {
            item.CreatedBy = record.CreatedBy;
            item.CreatedAt = record.CreatedAt;
            item.UpdatedBy = record.UpdatedBy;
            item.UpdatedAt = record.UpdatedAt;
            item.ETag = record.ETag;
        }

        private static string Normalize(string? value)
            => string.IsNullOrWhiteSpace(value) ? IHasOrg.Global : value.Trim();

        /// <summary>本次调用的组织范围；规则全在 <see cref="OrgScope"/>，这里不另判断。</summary>
        private OrgScope Scope => OrgScope.For(_currentUser);

        /// <summary>
        /// 唯一的读管道：所有读内容行的方法都从这里取查询。用户会话按 OrgScope 过滤（调用方给的组织/企业不起作用）；
        /// 系统会话不过滤；给了组织必须同时给企业（"*" = 全部企业），按“该值 + 全局”收窄。
        /// </summary>
        private ISugarQueryable<ContentItemRecord> Query(string? orgId = null, string? enterpriseId = null)
            => Scoped(_db.Queryable<ContentItemRecord>(), orgId, enterpriseId);

        /// <summary>同 <see cref="Query"/> 的组织规则，也用于列表查的模型索引表（行上带着内容行的组织）。</summary>
        private ISugarQueryable<T> Scoped<T>(ISugarQueryable<T> rows, string? orgId, string? enterpriseId) where T : class, IHasSharedOrg, new()
        {
            var scope = Scope;
            if (!scope.IsSystem)
            {
                // 用户会话的范围只来自会话；调用方带了别的组织/企业就拒绝，不悄悄忽略
                // 范围条件只来自库客户端的查询过滤器（SqlSugarQueryFilters，按同一请求的会话），这里不再重复拼一遍
                scope.EnsureRequested(orgId, enterpriseId);
                return rows;
            }

            const string global = IHasOrg.Global;
            if (orgId != null && enterpriseId == null)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("系统调用指定组织时必须同时指定企业；要跨全部企业请显式传 \"*\"。");
            if (orgId != null)
            {
                var org = Normalize(orgId);
                rows = rows.Where(r => r.OrgId == org || r.OrgId == global);
            }
            if (enterpriseId != null && enterpriseId.Trim() != global)
            {
                var enterprise = Normalize(enterpriseId);
                rows = rows.Where(r => r.EnterpriseId == enterprise || r.EnterpriseId == global);
            }
            return rows;
        }

        private async Task<string> FlatJsonAsync(ContentItem item)
        {
            var definition = await _definitions.GetTypeDefinitionAsync(item.ContentType);
            return ContentValueLayout.Flatten(item.Data, definition).ToJsonString();
        }

        /// <summary>
        /// 取类型定义；本次要用的可筛选自有字段（fields 为空时取全部可筛选自有字段）在缓存里没有 FieldId 时，
        /// 从库里重读一次定义（别的节点刚加/改了字段）。重读后还没有的，由 ContentIndexQuery.FieldId 抛错。
        /// 筛选字段在缓存里不存在也重读；排序名不是自有字段的（如 Code/Name）不触发重读。
        /// </summary>
        private async Task<ContentTypeDefinition?> DefinitionWithFieldIdsAsync(
            string contentType, IReadOnlyCollection<string>? fields, IReadOnlyCollection<string>? mustExist)
        {
            var definition = await _definitions.GetTypeDefinitionAsync(contentType);
            var own = definition?.Parts.FirstOrDefault(part =>
                string.Equals(part.Name, definition.Name, StringComparison.OrdinalIgnoreCase));
            if (own == null) return definition;
            var needed = own.PartDefinition.Fields.Where(f => f.GetSettings<ContentPartFieldSettings>().Filterable
                && (fields == null || fields.Contains(f.Name, StringComparer.OrdinalIgnoreCase)));
            // 筛选用到的字段缓存里根本没有（别的节点刚加的），也重读一次
            bool Unknown(ContentTypeDefinition? d) => mustExist != null && mustExist.Any(name =>
                d?.Parts.FirstOrDefault(part => string.Equals(part.Name, d.Name, StringComparison.OrdinalIgnoreCase))?
                    .PartDefinition.Fields.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) != true);
            if (!Unknown(definition) && !needed.Any(f => f.Id == null))
                return definition;

            // 重读按类型单飞、5 秒内最多一次（见 RefreshTypeDefinitionAsync）；重读后筛选字段仍不存在就直接拒绝
            var refreshed = await _definitions.RefreshTypeDefinitionAsync(contentType);
            if (Unknown(refreshed))
                throw new InvalidOperationException($"内容类型 [{contentType}] 没有可筛选的字段：{string.Join(",", mustExist!)}");
            return refreshed;
        }

        /// <summary>
        /// 索引按 <see cref="ContentValueIndex"/>（多值字段）和 <see cref="ContentIndexTable"/>（编码、名称、单值字段）重写，与重建同一套规则。
        /// 数据（JSON）没变时值表不动，模型索引表那一行照写（编码、名称在里面）。调用方在同一事务里。
        /// </summary>
        private async Task SyncIndexesAsync(ContentItemRecord record, bool existing, bool valuesChanged)
        {
            var definition = await DefinitionWithFieldIdsAsync(record.ContentType, null, null);
            if (valuesChanged)
            {
                var rows = ContentValueIndex.Expected(record, definition);
                if (!existing) await ContentValueIndex.InsertAsync(_db, rows);
                else await ContentValueIndex.SyncAsync(_db, new[] { (record, rows) });
            }
            if (ContentIndexTable.For(definition) is { } table)
                await table.SaveAsync(_db, record, existing);
        }

        private Task InTransactionAsync(Func<Task> work)
            => _transactions.ExecuteTransactionAsync(work, typeof(ContentItemRecord), typeof(ContentValueRecord));

        private async Task<ContentItem> LoadAsync(ContentItem item)
        {
            var definition = await _definitions.GetTypeDefinitionAsync(item.ContentType);
            ContentValueLayout.Expand(item, definition);
            var context = new LoadContentContext(item);
            foreach (var h in _handlers) await h.LoadingAsync(context);
            foreach (var h in _handlers) await h.LoadedAsync(context);
            return item;
        }
    }
}

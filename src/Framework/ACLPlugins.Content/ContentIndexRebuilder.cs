using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Content;
using ACLPlugins.Content.Metadata;
using SqlSugar;

namespace ACLPlugins.Core.Content
{
    /// <summary>
    /// 按 Id 键集分页读内容行（每批一次查询），用和保存同一套规则（<see cref="ContentValueIndex"/>）算出应有的值行，
    /// 每批一个事务做差异写。已经正确的批次不产生任何写入，所以中途失败后再跑一遍即从第一个没修好的批次续上，
    /// 不需要另存检查点。内容行经同一个库客户端读取，查询过滤器（组织范围）照常生效。
    /// </summary>
    public sealed class ContentIndexRebuilder : IContentIndexRebuilder
    {
        private readonly ISqlSugarClient _db;
        private readonly IContentDefinitionManager _definitions;

        public ContentIndexRebuilder(ISqlSugarClient db, IContentDefinitionManager definitions)
        {
            _db = db;
            _definitions = definitions;
        }

        public async Task RebuildAsync(string? contentType, int batchSize, CancellationToken cancellationToken = default)
        {
            if (batchSize <= 0) throw new ArgumentOutOfRangeException(nameof(batchSize));
            var definitions = new Dictionary<string, ContentTypeDefinition?>(StringComparer.Ordinal);
            var lastId = long.MinValue;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var after = lastId;
                var query = _db.Queryable<ContentItemRecord>().Where(r => r.Id > after);
                if (contentType != null) query = query.Where(r => r.ContentType == contentType);
                var batch = await query.OrderBy(r => r.Id).Take(batchSize).ToListAsync();
                if (batch.Count == 0) return;

                var items = new List<(ContentItemRecord, List<ContentValueRecord>)>(batch.Count);
                foreach (var record in batch)
                    items.Add((record, ContentValueIndex.Expected(record, await DefinitionAsync(definitions, record.ContentType))));

                await InTransactionAsync(async () =>
                {
                    await ContentValueIndex.SyncAsync(_db, items);
                    foreach (var type in batch.GroupBy(r => r.ContentType))
                        if (ContentIndexTable.For(await DefinitionAsync(definitions, type.Key)) is { } table)
                            await table.WriteAsync(_db, type.ToList());
                });
                lastId = batch[^1].Id;
                if (batch.Count < batchSize) return;
            }
        }

        private async Task<ContentTypeDefinition?> DefinitionAsync(Dictionary<string, ContentTypeDefinition?> cache, string type)
        {
            if (cache.TryGetValue(type, out var known)) return known;
            var definition = await _definitions.GetTypeDefinitionAsync(type);
            // 缓存里的定义缺 FieldId（别的节点刚加了字段）就重读一次；重读后还缺由 ContentIndexQuery.FieldId 报错
            if (ContentValueIndex.MissingFieldIds(definition))
                definition = await _definitions.RefreshTypeDefinitionAsync(type);
            return cache[type] = definition;
        }

        private async Task InTransactionAsync(Func<Task> work)
        {
            if (_db.Ado.IsAnyTran())
            {
                await work();
                return;
            }
            await _db.Ado.BeginTranAsync();
            try
            {
                await work();
                await _db.Ado.CommitTranAsync();
            }
            catch
            {
                await _db.Ado.RollbackTranAsync();
                throw;
            }
        }
    }
}

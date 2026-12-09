using ACL.SharedEntities;
using ACLPlugins.Data;
using System.Text.Json.Nodes;
using ACLPlugins.Content;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using SqlSugar;

namespace ACLPlugins.Core.Content
{
    /// <summary>
    /// 多值字段（选择器）的值索引行（SYS_CONTENT_VALUE）的唯一来源，单值字段在模型索引表（<see cref="ContentIndexTable"/>）。
    /// 由内容行的扁平 JSON + 类型定义算出应有的行，
    /// 再和库里已有的行按 (ItemId, FieldId, Ordinal) 对齐做差异写。保存和重建都走这里，所以两者写出的索引一致。
    /// 调用方负责事务。
    /// </summary>
    internal static class ContentValueIndex
    {
        public static ContentTypePartDefinition? OwnPart(ContentTypeDefinition? definition)
            => definition?.Parts.FirstOrDefault(part =>
                string.Equals(part.Name, definition.Name, StringComparison.OrdinalIgnoreCase));

        /// <summary>可筛选自有字段里有没拿到 FieldId 的（缓存是旧的，需要重读定义）。</summary>
        public static bool MissingFieldIds(ContentTypeDefinition? definition)
            => OwnPart(definition)?.PartDefinition.Fields
                .Any(f => f.GetSettings<ContentPartFieldSettings>().Filterable && f.Id == null) == true;

        /// <summary>这一内容行应有的值行（新 Id；与已有行对齐时沿用旧 Id）。</summary>
        public static List<ContentValueRecord> Expected(ContentItemRecord record, ContentTypeDefinition? definition)
        {
            var rows = new List<ContentValueRecord>();
            var own = OwnPart(definition);
            if (own == null) return rows;
            var flat = ContentJson.Parse(record.DataJson);
            foreach (var field in own.PartDefinition.Fields)
            {
                if (!field.GetSettings<ContentPartFieldSettings>().Filterable || !ContentIndexTable.IsMultiValue(field.FieldDefinition.Name)) continue;
                if (flat[field.Name] is not JsonNode node) continue;
                Collect(rows, record, ContentIndexQuery.FieldId(field), node);
            }
            return rows;
        }

        /// <summary>新建内容行：直接插入。</summary>
        public static async Task InsertAsync(ISqlSugarClient db, List<ContentValueRecord> rows)
        {
            if (rows.Count > 0) await db.Insertable(rows).ExecuteCommandAsync();
        }

        /// <summary>
        /// 一批已有内容行：一次读出它们的旧值行，值没变的不动，变了的更新（沿用旧 Id），多出来的删，新加的插。
        /// 值表没有查询过滤器，这里只按传进来的内容行（已经过读管道）的 Id + 组织/企业读写。
        /// </summary>
        public static async Task SyncAsync(ISqlSugarClient db, IReadOnlyList<(ContentItemRecord Record, List<ContentValueRecord> Rows)> items)
        {
            if (items.Count == 0) return;
            // 读旧值行带上内容行的组织/企业：值表没有查询过滤器，这一条件保证只读写本组织的值行（I20）。
            // 一批里组织/企业相同的内容行共用一次查询（重建时通常整批同一组织）
            var old = new List<ContentValueRecord>();
            foreach (var group in items.GroupBy(i => (i.Record.OrgId, i.Record.EnterpriseId)))
            {
                var (org, enterprise) = group.Key;
                var ids = group.Select(i => i.Record.Id).ToList();
                var query = db.Queryable<ContentValueRecord>().Where(v => v.OrgId == org && v.EnterpriseId == enterprise);
                query = ids.Count == 1 ? query.Where(v => v.ItemId == ids[0]) : query.Where(v => ids.Contains(v.ItemId));
                old.AddRange(await query.ToListAsync());
            }

            var byItem = old.GroupBy(v => v.ItemId).ToDictionary(g => g.Key, g => g.ToList());
            var stale = new List<long>();
            var updates = new List<ContentValueRecord>();
            var inserts = new List<ContentValueRecord>();
            foreach (var (record, rows) in items)
            {
                var byKey = new Dictionary<(long, int), ContentValueRecord>();
                foreach (var row in byItem.GetValueOrDefault(record.Id) ?? new List<ContentValueRecord>())
                {
                    if (!byKey.TryAdd((row.FieldId, row.Ordinal), row))
                        stale.Add(row.Id);
                }
                foreach (var row in rows)
                {
                    if (!byKey.Remove((row.FieldId, row.Ordinal), out var current))
                    {
                        inserts.Add(row);
                        continue;
                    }
                    if (SameValue(current, row)) continue;
                    row.Id = current.Id;
                    updates.Add(row);
                }
                stale.AddRange(byKey.Values.Select(v => v.Id));
            }

            if (stale.Count > 0)
                await db.Deleteable<ContentValueRecord>().Where(v => stale.Contains(v.Id)).ExecuteCommandAsync();
            if (updates.Count > 0)
                await db.Updateable(updates).ExecuteCommandAsync();
            if (inserts.Count > 0)
                await db.Insertable(inserts).ExecuteCommandAsync();
        }

        private static bool SameValue(ContentValueRecord a, ContentValueRecord b)
            => a.ContentType == b.ContentType && a.OrgId == b.OrgId && a.EnterpriseId == b.EnterpriseId
               && string.Equals(a.TextValue, b.TextValue, StringComparison.Ordinal)
               && a.NumberValue == b.NumberValue && a.Flag == b.Flag && a.At == b.At;

        private static void Collect(List<ContentValueRecord> rows, ContentItemRecord record, long fieldId, JsonNode node)
        {
            var ordinal = 0;
            foreach (var entry in node is JsonArray array ? array : new JsonArray(node.DeepClone()))
            {
                if (entry == null) continue;
                rows.Add(new ContentValueRecord
                {
                    Id = ACLPlugins.Core.Framework.EntityRuntime.NextLongId(),
                    ItemId = record.Id,
                    ContentType = record.ContentType,
                    OrgId = record.OrgId,
                    EnterpriseId = record.EnterpriseId,
                    FieldId = fieldId,
                    Ordinal = ordinal++,
                    // 空串在五个库里统一存 NULL（不依赖 Oracle 把 '' 当 NULL）；字段缺失则根本没有这一行
                    TextValue = (string?)ContentIndexTable.Value(ContentIndexKind.Text, entry)
                });
            }
        }
    }
}

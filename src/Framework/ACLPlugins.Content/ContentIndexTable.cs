using System.Text.Json.Nodes;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Data.Dialects;
using SqlSugar;

namespace ACLPlugins.Core.Content
{
    /// <summary>索引列里存的值的种类，决定列类型和怎么比较。</summary>
    internal enum ContentIndexKind
    {
        Text,
        Number,
        Flag,
        At
    }

    /// <summary>
    /// 模型专属索引表（<c>SYS_CONTENT_IX_{模型Id}</c>），以 ItemId 为主键，保存内容固定列及单值可筛选字段索引供列表分页与计数。
    /// 多值字段仍在 <c>SYS_CONTENT_VALUE</c> 中维护。
    /// </summary>
    internal sealed class ContentIndexTable
    {
        public const string Prefix = "SYS_CONTENT_IX_";
        public const string Key = nameof(ContentIndexRow.ItemId);

        /// <summary>
        /// 从内容行抄过来的列；组织两列让框架的组织过滤直接落在这张表上。
        /// 组织不建索引：会话看到的是本组织 + 全局，几乎是整个模型，组织条件只在有序扫描时顺带判断；
        /// 建了索引，没有统计信息的库（SQLite）会当它很有选择性，改成按组织取全部再排序。
        /// </summary>
        private static readonly string[] ItemColumns =
        {
            nameof(ContentIndexRow.Code), nameof(ContentIndexRow.Name), nameof(ContentIndexRow.OrgId), nameof(ContentIndexRow.EnterpriseId)
        };

        private ContentIndexTable(long typeId, string contentType, IReadOnlyList<ContentIndexColumn> columns)
        {
            TypeId = typeId;
            Name = Prefix + typeId;
            ContentType = contentType;
            Columns = columns;
        }

        public long TypeId { get; }

        public string Name { get; }

        public string ContentType { get; }

        public IReadOnlyList<ContentIndexColumn> Columns { get; }

        public ContentIndexColumn? Find(ContentPartFieldDefinition field)
            => field.Id is { } id ? Columns.FirstOrDefault(c => c.FieldId == id) : null;

        /// <summary>模型的索引表；模型没保存过时为 null。</summary>
        public static ContentIndexTable? For(ContentTypeDefinition? type)
        {
            if (type?.Id is not { } typeId) return null;
            var fields = ContentValueIndex.OwnPart(type)?.PartDefinition.Fields
                .Where(f => f.GetSettings<ContentPartFieldSettings>().Filterable && !IsMultiValue(f.FieldDefinition.Name))
                .Select(f => new ContentIndexColumn(ContentIndexQuery.FieldId(f), f.Name, KindOf(f.FieldDefinition.Name)))
                .ToList();
            return new ContentIndexTable(typeId, type.Name, fields ?? new List<ContentIndexColumn>());
        }

        /// <summary>
        /// 按存储里的定义行同步全部模型的索引表（保存定义后、启动时各一次），新建的表、补上的列按 DataJson 回填。
        /// 模型自有字段存成 (模型, 空组件) 或 (空模型, 和模型同名的组件) 两种行，见 DatabaseContentDefinitionStore。
        /// </summary>
        public static async Task SyncAsync(ISqlSugarClient db)
        {
            var types = await db.Queryable<ContentTypeRecord>().ToListAsync();
            var fields = await db.Queryable<ContentFieldRecord>().ToListAsync();
            bool Own(ContentFieldRecord f, string type)
                => (string.Equals(f.TypeCode, type, StringComparison.OrdinalIgnoreCase) && f.PartCode.Length == 0)
                   || (f.TypeCode.Length == 0 && string.Equals(f.PartCode, type, StringComparison.OrdinalIgnoreCase));
            var tables = types
                .Select(t => (Type: t, Columns: fields
                    .Where(f => Own(f, t.Code) && f.Filterable && !IsMultiValue(f.FieldType))
                    .Select(f => new ContentIndexColumn(f.Id, f.Code, KindOf(f.FieldType)))
                    .ToList()))
                .Select(t => new ContentIndexTable(t.Type.Id, t.Type.Code, t.Columns))
                .ToList();
            foreach (var table in SyncSchema(db, tables))
                await table.FillAsync(db);
        }

        /// <summary>选择器存的是一组编码或 Id，一个内容项多个值。</summary>
        public static bool IsMultiValue(string fieldType) => fieldType is
            nameof(ContentPickerField) or nameof(DictPickerField) or nameof(EntityPickerField) or nameof(TaxonomyField);

        public static ContentIndexKind KindOf(string fieldType) => fieldType switch
        {
            nameof(NumericField) => ContentIndexKind.Number,
            nameof(BooleanField) => ContentIndexKind.Flag,
            nameof(DateTimeField) => ContentIndexKind.At,
            _ => ContentIndexKind.Text
        };

        /// <summary>JSON 里的一个值在索引里的表示；取不出来（格式不对、空串）为 null。值表和索引表都过这一道。</summary>
        public static object? Value(ContentIndexKind kind, JsonNode? node)
        {
            switch (kind)
            {
                case ContentIndexKind.Number:
                    return ContentValueLayout.TryNumber(node, out var number) ? number : null;
                case ContentIndexKind.Flag:
                    return node is JsonValue flag && flag.TryGetValue<bool>(out var bit) ? bit : null;
                case ContentIndexKind.At:
                    return ContentValueLayout.TryAt(node, out var at) ? at : null;
                default:
                    if (node == null) return null;
                    var text = ContentValueLayout.IndexText(node is JsonValue value && value.TryGetValue<string>(out var s) ? s : node.ToJsonString());
                    return text.Length == 0 ? null : text;
            }
        }

        /// <summary>
        /// 让库里的索引表和这些模型一致：缺表建表，缺列补列建索引，多余的列删掉，不在名单里的索引表删掉。
        /// 返回新建了表或补了列的表（调用方按 DataJson 回填）。不在事务里调用：MySQL、Oracle 的 DDL 会提交当前事务。
        /// </summary>
        private static IReadOnlyList<ContentIndexTable> SyncSchema(ISqlSugarClient db, IReadOnlyList<ContentIndexTable> tables)
        {
            var dialect = SqlDialectFactory.Of(db);
            var prefix = dialect.PhysicalName(Prefix);
            var existing = SchemaBuilder.TableNames(db)
                .Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
                .ToList();
            foreach (var stale in existing.Where(n => !tables.Any(t => dialect.PhysicalName(t.Name) == n)))
                db.DbMaintenance.DropTable(stale);

            var changed = new List<ContentIndexTable>();
            foreach (var table in tables)
            {
                var physical = dialect.PhysicalName(table.Name);
                var columns = ColumnsOf(db, physical);
                // 开发期不做迁移：没有内容行列的旧表删掉重建
                if (columns.Count > 0 && !columns.Contains(dialect.PhysicalName(nameof(ContentIndexRow.Code))))
                {
                    db.DbMaintenance.DropTable(physical);
                    columns.Clear();
                }
                var created = columns.Count == 0;
                if (created)
                {
                    db.Ado.ExecuteCommand(CreateTable(db, table.Name));
                    EnsureIndex(db, table.Name, $"IX_{table.TypeId}_CODE", nameof(ContentIndexRow.Code), Key);
                    EnsureIndex(db, table.Name, $"IX_{table.TypeId}_NAME", nameof(ContentIndexRow.Name), nameof(ContentIndexRow.Code), Key);
                    columns = ColumnsOf(db, physical);
                }

                var fixedColumns = ItemColumns.Prepend(Key).Select(dialect.PhysicalName).ToHashSet(StringComparer.Ordinal);
                foreach (var stale in columns.Where(c => !fixedColumns.Contains(c)
                             && !table.Columns.Any(w => dialect.PhysicalName(w.Name) == c)).ToList())
                {
                    SchemaBuilder.DropIndex(db, table.Name, IndexName(stale));
                    db.Ado.ExecuteCommand(dialect.DropColumn(table.Name, stale));
                }

                var added = false;
                foreach (var column in table.Columns.Where(c => !columns.Contains(dialect.PhysicalName(c.Name))))
                {
                    db.Ado.ExecuteCommand(dialect.AddColumn(table.Name, column.Name, ColumnType(db, column.Kind), null, false));
                    EnsureIndex(db, table.Name, IndexName(column.Name), column.Name, Key);
                    added = true;
                }
                if (created || added) changed.Add(table);
            }
            return changed;
        }

        private static HashSet<string> ColumnsOf(ISqlSugarClient db, string physical)
            => SchemaBuilder.ColumnNames(db, physical);

        /// <summary>建索引失败直接抛：保存定义不能留下半张没有索引的表（设计决定 0006）。走数据内核 EnsureIndex（设计决定 0004）。</summary>
        private static void EnsureIndex(ISqlSugarClient db, string table, string indexName, params string[] columns)
            => SchemaBuilder.EnsureIndex(db, table, indexName, columns);

        /// <summary>主键 + 内容行的列；内容行的列类型、可空性取内容表实体的映射，比较、排序规则和内容表一致。</summary>
        private static string CreateTable(ISqlSugarClient db, string table)
        {
            var dialect = SqlDialectFactory.Of(db);
            var item = db.EntityMaintenance.GetEntityInfo<ContentItemRecord>();
            var columns = ItemColumns.Select(c => $"{dialect.Identifier(c)} {SchemaBuilder.ColumnType(db, typeof(ContentItemRecord), c)}"
                + (item.Columns.First(i => i.PropertyName == c).IsNullable ? " NULL" : " NOT NULL"));
            return $"CREATE TABLE {dialect.Identifier(table)} ({dialect.Identifier(Key)} {SchemaBuilder.ColumnType(db, typeof(long))} NOT NULL PRIMARY KEY, {string.Join(", ", columns)})";
        }

        /// <summary>
        /// 保存一条内容：已有的行按 ItemId 原地更新（只有值变了的列动各自的索引，先删后插会动全部索引），没有行才插入。调用方负责事务。
        /// </summary>
        public async Task SaveAsync(ISqlSugarClient db, ContentItemRecord record, bool existing)
        {
            var dialect = SqlDialectFactory.Of(db);
            var row = Parameters(db, record, 0);
            if (existing)
            {
                var set = string.Join(", ", ColumnNames.Skip(1).Select((c, i) => $"{dialect.Identifier(c)} = {row[i + 1].ParameterName}"));
                if (await db.Ado.ExecuteCommandAsync($"UPDATE {dialect.Identifier(Name)} SET {set} WHERE {dialect.Identifier(Key)} = {row[0].ParameterName}", row) > 0)
                    return;
            }
            await InsertAsync(db, new[] { row });
        }

        /// <summary>这些内容行在索引表里的行按 DataJson 整批重写（先删后插，重建、回填用）。调用方负责事务。</summary>
        public async Task WriteAsync(ISqlSugarClient db, IReadOnlyList<ContentItemRecord> records)
        {
            if (records.Count == 0) return;
            await DeleteAsync(db, records.Select(r => r.Id).ToList());
            // SQL Server 一条 VALUES 最多 1000 行
            var perStatement = Math.Clamp(SqlInList.MaxParameters / ColumnNames.Count, 1, 1000);
            foreach (var chunk in records.Chunk(perStatement))
                await InsertAsync(db, chunk.Select((record, n) => Parameters(db, record, n)).ToList());
        }

        private Task InsertAsync(ISqlSugarClient db, IReadOnlyList<SugarParameter[]> rows)
        {
            var dialect = SqlDialectFactory.Of(db);
            var columns = string.Join(", ", ColumnNames.Select(dialect.Identifier));
            var values = string.Join(", ", rows.Select(row => "(" + string.Join(", ", row.Select(p => p.ParameterName)) + ")"));
            return db.Ado.ExecuteCommandAsync($"INSERT INTO {dialect.Identifier(Name)} ({columns}) VALUES {values}", rows.SelectMany(r => r).ToArray());
        }

        /// <summary>全部列：ItemId、内容行的列、字段列。</summary>
        private IReadOnlyList<string> ColumnNames => ItemColumns.Prepend(Key).Concat(Columns.Select(c => c.Name)).ToList();

        /// <summary>一行的参数，按 <see cref="ColumnNames"/> 的顺序。每个参数按列的种类带类型：PostgreSQL 不认无类型的 NULL。</summary>
        private SugarParameter[] Parameters(ISqlSugarClient db, ContentItemRecord record, int row)
        {
            var dialect = SqlDialectFactory.Of(db);
            var prefix = InstanceFactory.GetSqlbuilder(db.CurrentConnectionConfig).SqlParameterKeyWord + "ix" + row + "_";
            var flat = ContentJson.Parse(record.DataJson);
            var own = new object?[] { record.Code, record.Name, record.OrgId, record.EnterpriseId };
            var parameters = new SugarParameter[1 + own.Length + Columns.Count];
            parameters[0] = new SugarParameter(prefix + "k", record.Id) { DbType = System.Data.DbType.Int64 };
            for (var i = 0; i < own.Length; i++)
                parameters[1 + i] = new SugarParameter(prefix + "c" + i, own[i]) { DbType = System.Data.DbType.String };
            for (var i = 0; i < Columns.Count; i++)
            {
                var kind = Columns[i].Kind;
                var value = Value(kind, flat[Columns[i].Field]);
                parameters[1 + own.Length + i] = new SugarParameter(prefix + i, value is DateTime at ? dialect.TimeValue(at) : value)
                {
                    DbType = kind switch
                    {
                        ContentIndexKind.Number => System.Data.DbType.Decimal,
                        ContentIndexKind.Flag => System.Data.DbType.Boolean,
                        ContentIndexKind.At => dialect.TimeDbType,
                        _ => System.Data.DbType.String
                    }
                };
            }
            return parameters;
        }

        /// <summary>按 DataJson 重写这一模型的全部行。表结构是全库的，每个组织的行都要有，所以用显式系统会话读。</summary>
        private async Task FillAsync(ISqlSugarClient db)
        {
            const int batchSize = 1000;
            var lastId = long.MinValue;
            while (true)
            {
                var after = lastId;
                List<ContentItemRecord> batch;
                using (ACLPlugins.Security.DataAuthContext.LoadAll("索引表新建表或补列：按 DataJson 回填所有组织的内容行"))
                    batch = await db.Queryable<ContentItemRecord>()
                        .Where(r => r.ContentType == ContentType && r.Id > after)
                        .OrderBy(r => r.Id).Take(batchSize).ToListAsync();
                if (batch.Count == 0) return;
                await WriteAsync(db, batch);
                lastId = batch[^1].Id;
            }
        }

        public async Task DeleteAsync(ISqlSugarClient db, IReadOnlyList<long> itemIds)
        {
            var dialect = SqlDialectFactory.Of(db);
            foreach (var batch in SqlInList.Split(db, itemIds.Cast<object?>().ToList(), "ix"))
                await db.Ado.ExecuteCommandAsync(
                    $"DELETE FROM {dialect.Identifier(Name)} WHERE {dialect.Identifier(Key)} IN ({batch.Placeholders})", batch.Parameters.ToArray());
        }

        private static string IndexName(string column) => "IX_" + column;

        private static string ColumnType(ISqlSugarClient db, ContentIndexKind kind) => kind switch
        {
            ContentIndexKind.Number => "decimal(28,8)",
            ContentIndexKind.Flag => SchemaBuilder.ColumnType(db, typeof(bool)),
            ContentIndexKind.At => SqlDialectFactory.Of(db).MillisecondTime,
            _ => SqlDialectFactory.Of(db).ByteOrderedText(ContentValueRecord.TextMaxBytes)
        };
    }

    internal sealed record ContentIndexColumn(long FieldId, string Field, ContentIndexKind Kind)
    {
        public string Name => Kind switch
        {
            ContentIndexKind.Number => "N",
            ContentIndexKind.Flag => "B",
            ContentIndexKind.At => "D",
            _ => "T"
        } + FieldId;
    }

    /// <summary>
    /// 列表查索引表用的行形状；表名按模型用 AS 指定，字段列按名字在 SQL 里引用。
    /// 实现 <see cref="IHasSharedOrg"/>：框架按会话加的组织过滤落在索引表上，和内容表同一套规则。
    /// </summary>
    [SugarTable(ContentIndexTable.Prefix)]
    internal sealed class ContentIndexRow : IHasSharedOrg
    {
        [SugarColumn(IsPrimaryKey = true)]
        public long ItemId { get; set; }

        public string Code { get; set; } = "";

        public string? Name { get; set; }

        public string OrgId { get; set; } = IHasOrg.Global;

        public string EnterpriseId { get; set; } = IHasOrg.Global;
    }
}

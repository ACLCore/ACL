using ACL.SharedEntities;
using ACLPlugins.Data.Dialects;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace ACLPlugins.Core.Content
{
    /// <summary>内容模型用的固定表。每个模型自己的索引表见 <see cref="ContentIndexTable"/>。</summary>
    public static class ContentSchema
    {
        public static readonly Type[] Tables =
        {
            typeof(AppDocument),
            typeof(ContentCatalogRecord),
            typeof(ContentGroupRecord),
            typeof(ContentTypeRecord),
            typeof(ContentFieldRecord),
            typeof(ContentPartRecord),
            typeof(ContentTypePartRecord),
            typeof(ContentItemRecord),
            typeof(ContentValueRecord)
        };

        /// <summary>
        /// 值索引的四种值列，各建 <c>(FieldId, 值, ItemId, Ordinal)</c> 覆盖索引以支持直接定位筛选与有序分页。
        /// 不包含组织/企业列，避免拆分有序扫描，组织隔离由模型索引表查询过滤器把关。
        /// </summary>
        private static readonly (string Name, string Column)[] ValueColumns =
        {
            ("TEXT", nameof(ContentValueRecord.TextValue)),
            ("NUMBER", nameof(ContentValueRecord.NumberValue)),
            ("FLAG", nameof(ContentValueRecord.Flag)),
            ("AT", nameof(ContentValueRecord.At))
        };

        /// <summary>
        /// 没有的表建出来并建索引。已有表补缺列，不建索引，不改列的类型。
        /// SYS_CONTENT_ITEM：只有唯一键 UX_CONTENT_ITEM (ContentType, Code, OrgId, EnterpriseId)；列表查模型索引表，内容行按主键取。
        /// SYS_CONTENT_VALUE：唯一键 UX_CONTENT_VALUE (ItemId, FieldId, Ordinal) + 四个值索引；
        /// 唯一键以 ItemId 开头，按内容行删/读索引行也走它，不再单建 ItemId 索引。
        /// </summary>
        public static void Ensure(ISqlSugarClient db) => Ensure(db, null);

        /// <summary>同 <see cref="Ensure(ISqlSugarClient)"/>；建约束失败（不是“已存在”）写到 <paramref name="logger"/>（为 null 时写 Serilog）。</summary>
        public static void Ensure(ISqlSugarClient db, ILogger? logger)
        {
            var itemMissing = !SchemaBuilder.HasTable(db, db.EntityMaintenance.GetTableName(typeof(ContentItemRecord)));
            var valueMissing = !SchemaBuilder.HasTable(db, db.EntityMaintenance.GetTableName(typeof(ContentValueRecord)));
            new ACLPlugins.Data.SqlSugarDbContext(db).InitTables(Tables);
            if (itemMissing)
                Index<ContentItemRecord>(db, "UX_CONTENT_ITEM", true, "ContentType", "Code", "OrgId", "EnterpriseId");
            if (valueMissing)
            {
                Index<ContentValueRecord>(db, "UX_CONTENT_VALUE", true, "ItemId", "FieldId", "Ordinal");
                foreach (var (name, column) in ValueColumns)
                    Index<ContentValueRecord>(db, "IX_CONTENT_VALUE_" + name, "FieldId", column, "ItemId", "Ordinal");
            }
            OrgNotBlank<ContentItemRecord>(db, logger);
            OrgNotBlank<ContentValueRecord>(db, logger);
            ContentIndexTable.SyncAsync(db).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 组织/企业列 NOT NULL 之外再拒绝空串：全局只能是 *。走 <see cref="SchemaBuilder.EnsureNotBlank"/>。
        /// </summary>
        private static void OrgNotBlank<T>(ISqlSugarClient db, ILogger? logger)
        {
            var info = db.EntityMaintenance.GetEntityInfo<T>();
            var name = SqlDialectFactory.Of(db).PhysicalName(info.DbTableName);
            var columns = new[] { "OrgId", "EnterpriseId" }
                .Select(p => info.Columns.First(c => c.PropertyName == p).DbColumnName)
                .ToArray();
            try
            {
                SchemaBuilder.EnsureNotBlank(db, info.DbTableName, $"CK_{name}_ORG", columns);
            }
            catch (Exception ex)
            {
                const string template = "[ContentSchema] 表 {Table} 的组织非空约束没有建成";
                if (logger != null) logger.LogWarning(ex, template, name);
                else Serilog.Log.Warning(ex, template, name);
            }
        }

        private static void Index<T>(ISqlSugarClient db, string indexName, params string[] properties)
            => Index<T>(db, indexName, false, properties);

        /// <summary>按物理名建索引，幂等。走 <see cref="ACLPlugins.Data.Dialects.SchemaBuilder.EnsureIndex"/>。</summary>
        private static void Index<T>(ISqlSugarClient db, string indexName, bool unique, params string[] properties)
        {
            var info = db.EntityMaintenance.GetEntityInfo<T>();
            var columns = properties.Select(p => info.Columns.First(c => c.PropertyName == p).DbColumnName).ToArray();
            ACLPlugins.Data.Dialects.SchemaBuilder.EnsureIndex(db, info.DbTableName, indexName, unique, columns);
        }
    }
}

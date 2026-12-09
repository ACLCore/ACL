using System;
using System.Globalization;
using System.Linq;
using SqlSugar;
using ACLPlugins.Data;

namespace ACLPlugins.Data.Dialects
{
    /// <summary>
    /// 已有表的结构变更，由实体元数据生成（设计决定 0004）。补出来的列与 CodeFirst 新建的列同一类型、同一可空性。
    /// </summary>
    public static class SchemaBuilder
    {
        /// <summary>目录里有没有这个物理表名。比较用库自己的等号。</summary>
        public static bool HasTable(ISqlSugarClient db, string name)
            => db.Ado.GetInt(SqlDialectFactory.Of(db).TableExistsSql, new { n = name }) > 0;

        /// <summary>这张表上的列名，按存下来的名字。表名不再转换。</summary>
        public static HashSet<string> ColumnNames(ISqlSugarClient db, string table)
        {
            var dialect = SqlDialectFactory.Of(db);
            return new HashSet<string>(db.Ado.SqlQuery<string>(dialect.ColumnNamesSql, new { n = table }) ?? new List<string>(), StringComparer.Ordinal);
        }

        /// <summary>这张表上的索引名，按存下来的名字。表名不再转换。</summary>
        public static HashSet<string> IndexNames(ISqlSugarClient db, string table)
        {
            var dialect = SqlDialectFactory.Of(db);
            return new HashSet<string>(db.Ado.SqlQuery<string>(dialect.IndexNamesSql, new { n = table }) ?? new List<string>(), StringComparer.Ordinal);
        }

        /// <summary>当前库里的表名，按存下来的名字。</summary>
        public static List<string> TableNames(ISqlSugarClient db)
            => db.Ado.SqlQuery<string>(SqlDialectFactory.Of(db).TableNamesSql) ?? new List<string>();

        /// <summary>这张表上的约束名（SQLite 为触发器名），按存下来的名字。表名不再转换。</summary>
        public static HashSet<string> ConstraintNames(ISqlSugarClient db, string table)
        {
            var dialect = SqlDialectFactory.Of(db);
            return new HashSet<string>(db.Ado.SqlQuery<string>(dialect.ConstraintNamesSql, new { n = table }) ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 列不能是空串（Oracle 把空串当 NULL，NOT NULL 已挡住；SQLite 不能给已有表加 CHECK，用触发器；其余库先查目录再加 CHECK 约束）。
        /// </summary>
        public static void EnsureNotBlank(ISqlSugarClient db, string table, string constraintName, params string[] columns)
        {
            if (db == null || string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(constraintName) || columns == null || columns.Length == 0)
                throw new ArgumentException("EnsureNotBlank requires table, constraint name, and at least one column.");

            var dialect = SqlDialectFactory.Of(db);
            var physicalTable = dialect.PhysicalName(table);
            var physicalConstraint = dialect.PhysicalName(constraintName);
            var physicalColumns = columns.Select(dialect.PhysicalName).ToArray();

            switch (dialect.DbType)
            {
                case DbType.Oracle:
                    return;
                case DbType.Sqlite:
                    var existingTriggers = ConstraintNames(db, physicalTable);
                    foreach (var when in new[] { "INSERT", "UPDATE" })
                    {
                        var trigger = dialect.PhysicalName($"TR_{physicalTable}_ORG_{when}");
                        if (existingTriggers.Contains(trigger)) continue;
                        var newBlank = string.Join(" OR ", physicalColumns.Select(c => $"NEW.{dialect.Quote(c)} = ''"));
                        db.Ado.ExecuteCommand($"""
                            CREATE TRIGGER IF NOT EXISTS {dialect.Quote(trigger)} BEFORE {when} ON {dialect.Quote(physicalTable)}
                            WHEN {newBlank}
                            BEGIN SELECT RAISE(ABORT, 'OrgId/EnterpriseId cannot be empty; use * for global'); END
                            """);
                    }
                    return;
                default:
                    if (ConstraintNames(db, physicalTable).Contains(physicalConstraint))
                        return;
                    var blank = string.Join(" OR ", physicalColumns.Select(c => $"{dialect.Quote(c)} = ''"));
                    db.Ado.ExecuteCommand($"ALTER TABLE {dialect.Quote(physicalTable)} ADD CONSTRAINT {dialect.Quote(physicalConstraint)} CHECK (NOT ({blank}))");
                    return;
            }
        }

        /// <summary>
        /// 表里缺的列按实体映射补上；已有的不动。新建实体时的属性值作默认值、旧行按它回填，否则旧行读出来的 NULL 会被 <c>= false</c> 之类的条件漏掉。
        /// </summary>
        public static void AddMissingColumns<TEntity>(ISqlSugarClient db, params string[] propertyNames) where TEntity : class, new()
            => TryAddMissingColumns(db, typeof(TEntity), propertyNames);

        /// <summary>
        /// 表已存在时按实体映射补齐缺的列（未指定 <paramref name="propertyNames"/> 时检查全部落库列）并返回 true；表不存在返回 false。
        /// </summary>
        public static bool TryAddMissingColumns(ISqlSugarClient db, Type entityType, params string[] propertyNames)
        {
            var info = db.EntityMaintenance.GetEntityInfo(entityType);
            var dialect = SqlDialectFactory.Of(db);
            var tableName = info.DbTableName;
            if (!HasTable(db, tableName)) return false;

            var fresh = Activator.CreateInstance(entityType)!;
            var targets = propertyNames is { Length: > 0 }
                ? propertyNames.Select(name => info.Columns.FirstOrDefault(c => c.PropertyName == name && !c.IsIgnore)
                    ?? throw new ArgumentException($"{entityType.Name}.{name} 不是落库列。", nameof(propertyNames)))
                : info.Columns.Where(c => !c.IsIgnore && !c.IsPrimarykey);

            var existing = ColumnNames(db, tableName);
            foreach (var column in targets)
            {
                if (existing.Contains(column.DbColumnName)) continue;

                var value = column.PropertyInfo.GetValue(fresh);
                var clr = column.PropertyInfo.PropertyType;
                var backfillNullable = clr.IsValueType && Nullable.GetUnderlyingType(clr) == null && clr != typeof(DateTime);
                var defaultValue = column.IsNullable && !backfillNullable ? null : Literal(dialect, value, column);
                db.Ado.ExecuteCommand(dialect.AddColumn(tableName, column.DbColumnName, TypeName(db, column), defaultValue, !column.IsNullable));
                existing.Add(column.DbColumnName);
            }
            return true;
        }

        /// <summary>
        /// 建索引（幂等：已有同名物理索引时不重建）。名字用物理名。失败直接抛——内容索引表等不能留下半张没有索引的表（设计决定 0006）。
        /// </summary>
        public static void EnsureIndex(ISqlSugarClient db, string table, string indexName, params string[] columns)
            => EnsureIndex(db, table, indexName, unique: false, columns);

        /// <summary>同 <see cref="EnsureIndex(ISqlSugarClient, string, string, string[])"/>。<paramref name="unique"/> 为真时建唯一索引。</summary>
        public static void EnsureIndex(ISqlSugarClient db, string table, string indexName, bool unique, params string[] columns)
        {
            if (db == null || string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(indexName) || columns == null || columns.Length == 0)
                throw new ArgumentException("EnsureIndex requires table, index name, and at least one column.");

            var dialect = SqlDialectFactory.Of(db);
            var physicalTable = dialect.PhysicalName(table);
            var physicalIndex = dialect.PhysicalName(indexName);
            var physicalColumns = columns.Select(dialect.PhysicalName).ToArray();
            if (IndexNames(db, physicalTable).Contains(physicalIndex))
                return;

            var kind = unique ? "UNIQUE INDEX" : "INDEX";
            var ifNotExists = dialect.DbType is DbType.Sqlite or DbType.PostgreSQL ? "IF NOT EXISTS " : "";
            var cols = string.Join(", ", physicalColumns.Select(dialect.Quote));
            db.Ado.ExecuteCommand($"CREATE {kind} {ifNotExists}{dialect.Quote(physicalIndex)} ON {dialect.Quote(physicalTable)} ({cols})");
        }

        /// <summary>建普通索引（幂等：已存在时不重建，建索引出错写 Warning 日志）。</summary>
        public static void CreateIndex(ISqlSugarClient db, string table, string indexName, params string[] columns)
        {
            if (db == null || string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(indexName) || columns == null || columns.Length == 0)
                return;

            try
            {
                EnsureIndex(db, table, indexName, columns);
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "[SchemaBuilder] 表 {Table} 索引 {Index} 创建未成功", table, indexName);
            }
        }

        /// <summary>[NotDuplicate] 声明的唯一索引，按物理名创建。已有同名索引时不动。</summary>
        public static void EnsureDeclaredUniqueIndexes(ISqlSugarClient db, Type entityType)
        {
            var info = db.EntityMaintenance.GetEntityInfo(entityType);
            foreach (var (name, columns) in SqlSugarEntityMapping.DeclaredUniqueIndexes(entityType, info))
                EnsureIndex(db, info.DbTableName, name, unique: true, columns);
        }

        /// <summary>按物理名删索引。</summary>
        public static void DropIndex(ISqlSugarClient db, string table, string indexName)
            => db.Ado.ExecuteCommand(SqlDialectFactory.Of(db).DropIndex(table, indexName));

        /// <summary>删掉 [NotDuplicate] 声明的、目录里已经有的唯一索引。</summary>
        public static void DropUniqueIndexes<TEntity>(ISqlSugarClient db)
        {
            var info = db.EntityMaintenance.GetEntityInfo<TEntity>();
            var dialect = SqlDialectFactory.Of(db);
            var existing = IndexNames(db, info.DbTableName);
            foreach (var (name, _) in SqlSugarEntityMapping.DeclaredUniqueIndexes(typeof(TEntity), info))
            {
                if (existing.Contains(dialect.PhysicalName(name)))
                    DropIndex(db, info.DbTableName, name);
            }
        }

        /// <summary>没有 <c>[Column(TypeName)]</c> 时 CodeFirst 给这个 CLR 类型建的列类型。</summary>
        public static string ColumnType(ISqlSugarClient db, Type clrType)
        {
            var clr = Nullable.GetUnderlyingType(clrType) ?? clrType;
            if (clr.IsEnum) clr = Enum.GetUnderlyingType(clr);
            return SqlDialectFactory.Of(db).DefaultColumnType(clr) ?? db.Ado.DbBind.GetDbTypeName(clr.Name);
        }

        /// <summary>实体一个落库列在 CodeFirst 下的列类型（含长度）。别的表要存同样的值、按同样的规则比较排序时用。</summary>
        public static string ColumnType(ISqlSugarClient db, Type entityType, string propertyName)
            => TypeName(db, db.EntityMaintenance.GetEntityInfo(entityType).Columns.First(c => c.PropertyName == propertyName));

        private static string TypeName(ISqlSugarClient db, EntityColumnInfo column)
        {
            var clr = Nullable.GetUnderlyingType(column.PropertyInfo.PropertyType) ?? column.PropertyInfo.PropertyType;
            if (clr.IsEnum) clr = Enum.GetUnderlyingType(clr);
            var type = !string.IsNullOrEmpty(column.DataType) ? column.DataType : ColumnType(db, clr);
            if (clr != typeof(string) || type.Contains('(')) return type;
            var length = column.Length > 0 ? column.Length : 255;
            return $"{type}({length})";
        }

        private static string Literal(ISqlDialect dialect, object? value, EntityColumnInfo column) => value switch
        {
            bool b => dialect.Boolean(b),
            string s => "'" + s.Replace("'", "''") + "'",
            null when column.PropertyInfo.PropertyType == typeof(string) => "''",
            Enum e => Convert.ToInt64(e, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            byte or short or int or long or decimal or double or float => Convert.ToString(value, CultureInfo.InvariantCulture)!,
            _ => throw new NotSupportedException($"{column.DbTableName}.{column.DbColumnName} 不可空，默认值 {value ?? "null"} 写不成字面量。")
        };
    }
}

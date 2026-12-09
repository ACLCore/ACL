using System;
using System.Collections.Generic;
using System.Linq;
using SqlSugar;

namespace ACLPlugins.Data.Dialects
{
    /// <summary>表名、列名、索引名的大小写。配置 <c>Database:IdentifierCase</c> 写 <c>Upper</c>、<c>U</c>、<c>Lower</c> 或 <c>L</c>，不区分大小写。没写时用大写。</summary>
    public enum IdentifierCase
    {
        Upper,
        Lower
    }

    /// <summary>支持的五种库各一份方言。</summary>
    public static class SqlDialectFactory
    {
        /// <summary>SQLite 时间列里的定长毫秒文本。</summary>
        public const string SqliteTimeFormat = "yyyy-MM-dd HH:mm:ss.fff";

        // 库忙时 Microsoft.Data.Sqlite 自己重试到命令超时，不用 busy_timeout
        private static readonly ISqlDialect Sqlite = new Dialect(DbType.Sqlite, '"', '"', booleanTrue: "1", booleanFalse: "0", fillNullableDefault: "",
            databaseSettings: ["PRAGMA journal_mode=WAL;"]);
        private static readonly ISqlDialect SqlServer = new Dialect(DbType.SqlServer, '[', ']', booleanTrue: "1", booleanFalse: "0", fillNullableDefault: " WITH VALUES", databaseSettings: []);
        private static readonly ISqlDialect MySql = new Dialect(DbType.MySql, '`', '`', booleanTrue: "1", booleanFalse: "0", fillNullableDefault: "", databaseSettings: []);
        private static readonly ISqlDialect PostgreSql = new Dialect(DbType.PostgreSQL, '"', '"', booleanTrue: "TRUE", booleanFalse: "FALSE", fillNullableDefault: "", databaseSettings: []);
        private static readonly ISqlDialect Oracle = new Dialect(DbType.Oracle, '"', '"', booleanTrue: "1", booleanFalse: "0", fillNullableDefault: "", databaseSettings: []);

        public static ISqlDialect For(DbType dbType) => dbType switch
        {
            DbType.Sqlite => Sqlite,
            DbType.SqlServer => SqlServer,
            DbType.MySql or DbType.MySqlConnector => MySql,
            DbType.PostgreSQL => PostgreSql,
            DbType.Oracle => Oracle,
            _ => throw new NotSupportedException($"不支持的数据库类型 {dbType}：只支持 SQLite、SQL Server、MySQL、PostgreSQL、Oracle。")
        };

        public static ISqlDialect Of(ISqlSugarClient db) => For(db.CurrentConnectionConfig.DbType);

        /// <summary>当前物理名大小写。宿主启动时按配置设置；没写配置时用大写。映射开始之前设好。</summary>
        public static IdentifierCase IdentifierCase { get; private set; } = IdentifierCase.Upper;

        public static void UseIdentifierCase(IdentifierCase identifierCase) => IdentifierCase = identifierCase;

        public static IdentifierCase ParseIdentifierCase(string? text)
        {
            var value = text?.Trim();
            if (string.IsNullOrEmpty(value)
                || value.Equals("Upper", StringComparison.OrdinalIgnoreCase)
                || value.Equals("U", StringComparison.OrdinalIgnoreCase))
                return IdentifierCase.Upper;
            if (value.Equals("Lower", StringComparison.OrdinalIgnoreCase)
                || value.Equals("L", StringComparison.OrdinalIgnoreCase))
                return IdentifierCase.Lower;
            throw new InvalidOperationException($"配置 Database:IdentifierCase 只能是 Upper、U、Lower 或 L，当前是 '{text}'。");
        }

        public static string ApplyIdentifierCase(string name) => ApplyIdentifierCase(name, IdentifierCase);

        public static string ApplyIdentifierCase(string name, IdentifierCase identifierCase)
            => identifierCase == IdentifierCase.Lower ? name.ToLowerInvariant() : name.ToUpperInvariant();

        /// <summary>只有一个词：没有下划线，按大小写边界也不会切开。这样的名字不组词。</summary>
        public static bool IsSingleWord(string name)
            => string.IsNullOrEmpty(name) || (name.IndexOf('_') < 0 && SplitWords(name).IndexOf('_') < 0);

        /// <summary>PascalCase 在单词边界加下划线。<c>UserName</c> 变成 <c>User_Name</c>，已经有下划线或整段大写的名字不再切开。</summary>
        public static string SplitWords(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            var built = new System.Text.StringBuilder(name.Length + 8);
            for (var i = 0; i < name.Length; i++)
            {
                var current = name[i];
                if (i > 0 && current != '_' && name[i - 1] != '_')
                {
                    var previous = name[i - 1];
                    var next = i + 1 < name.Length ? name[i + 1] : '\0';
                    var wordBoundary = char.IsUpper(current) && (char.IsLower(previous) || char.IsDigit(previous));
                    var acronymBoundary = char.IsUpper(current) && char.IsUpper(previous) && char.IsLower(next);
                    if (wordBoundary || acronymBoundary) built.Append('_');
                }
                built.Append(current);
            }
            return built.ToString();
        }

        /// <summary>实体属性映射出的物理列名，加好引号，可直接拼进 SQL 条件。</summary>
        public static string Column(ISqlSugarClient db, Type entityType, string propertyName)
        {
            var column = db.EntityMaintenance.GetEntityInfo(entityType).Columns
                .FirstOrDefault(c => c.PropertyName == propertyName && !c.IsIgnore);
            return Of(db).Quote(column?.DbColumnName ?? Of(db).PhysicalName(propertyName));
        }

        /// <summary>实体主键的物理列名，加好引号。</summary>
        public static string PrimaryKey(ISqlSugarClient db, Type entityType)
        {
            var pk = db.EntityMaintenance.GetEntityInfo(entityType).Columns.FirstOrDefault(c => c.IsPrimarykey);
            return Column(db, entityType, pk?.PropertyName ?? "Id");
        }

        /// <summary>事务内读取并加行级更新锁（SQLite 写事务本身串行，不拼锁子句）。</summary>
        public static ISugarQueryable<T> WithUpdateLock<T>(this ISugarQueryable<T> query)
            => query.Context.CurrentConnectionConfig.DbType == DbType.Sqlite ? query : query.With(SqlWith.UpdLock);

        private sealed class Dialect : ISqlDialect
        {
            private readonly char _open;
            private readonly char _close;
            private readonly string _true;
            private readonly string _false;
            private readonly string _fillNullableDefault;

            public Dialect(DbType dbType, char open, char close, string booleanTrue, string booleanFalse, string fillNullableDefault,
                string[] databaseSettings)
            {
                DbType = dbType;
                _open = open;
                _close = close;
                _true = booleanTrue;
                _false = booleanFalse;
                _fillNullableDefault = fillNullableDefault;
                DatabaseSettings = databaseSettings;
            }

            public DbType DbType { get; }

            public IReadOnlyList<string> DatabaseSettings { get; }

            public string PhysicalName(string name)
            {
                // 单个词不组词；对上 KnownName 就在末尾加 _。多个词照常组词，不再按保留字改。
                if (SqlDialectFactory.IsSingleWord(name))
                    return SqlReservedWords.Escape(SqlDialectFactory.ApplyIdentifierCase(name));
                return SqlDialectFactory.ApplyIdentifierCase(SqlDialectFactory.SplitWords(name));
            }

            public string Quote(string physicalName)
                => _open + physicalName.Replace(_close.ToString(), new string(_close, 2)) + _close;

            public string Identifier(string name)
                => string.Join(".", name.Split('.').Select(part => Quote(PhysicalName(part))));

            // 目录用库自己的等号认这个物理名。不另加排序规则。
            public string TableExistsSql => DbType switch
            {
                DbType.Sqlite => "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = @n",
                DbType.PostgreSQL => "SELECT COUNT(1) FROM pg_catalog.pg_tables WHERE schemaname = current_schema() AND tablename = @n",
                DbType.MySql or DbType.MySqlConnector => "SELECT COUNT(1) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name = @n",
                DbType.SqlServer => "SELECT COUNT(1) FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE s.name = SCHEMA_NAME() AND t.name = @n",
                DbType.Oracle => "SELECT COUNT(1) FROM USER_TABLES WHERE TABLE_NAME = :n",
                _ => throw new NotSupportedException($"不支持的数据库类型 {DbType}。")
            };

            public string ColumnNamesSql => DbType switch
            {
                DbType.Sqlite => "SELECT p.name FROM sqlite_master m, pragma_table_info(m.name) p WHERE m.type = 'table' AND m.name = @n",
                DbType.PostgreSQL => """
                    SELECT a.attname FROM pg_catalog.pg_attribute a
                    JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
                    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = current_schema() AND c.relname = @n AND a.attnum > 0 AND NOT a.attisdropped
                    """,
                DbType.MySql or DbType.MySqlConnector => "SELECT column_name FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = @n",
                DbType.SqlServer => """
                    SELECT c.name FROM sys.columns c
                    JOIN sys.tables t ON t.object_id = c.object_id
                    JOIN sys.schemas s ON s.schema_id = t.schema_id
                    WHERE s.name = SCHEMA_NAME() AND t.name = @n
                    """,
                DbType.Oracle => "SELECT COLUMN_NAME FROM USER_TAB_COLUMNS WHERE TABLE_NAME = :n",
                _ => throw new NotSupportedException($"不支持的数据库类型 {DbType}。")
            };

            public string IndexNamesSql => DbType switch
            {
                DbType.Sqlite => "SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = @n",
                DbType.PostgreSQL => """
                    SELECT ic.relname FROM pg_catalog.pg_index ix
                    JOIN pg_catalog.pg_class t ON t.oid = ix.indrelid
                    JOIN pg_catalog.pg_class ic ON ic.oid = ix.indexrelid
                    JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
                    WHERE n.nspname = current_schema() AND t.relname = @n
                    """,
                DbType.MySql or DbType.MySqlConnector => "SELECT DISTINCT index_name FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = @n",
                DbType.SqlServer => """
                    SELECT i.name FROM sys.indexes i
                    JOIN sys.tables t ON t.object_id = i.object_id
                    JOIN sys.schemas s ON s.schema_id = t.schema_id
                    WHERE s.name = SCHEMA_NAME() AND t.name = @n AND i.name IS NOT NULL
                    """,
                DbType.Oracle => "SELECT INDEX_NAME FROM USER_INDEXES WHERE TABLE_NAME = :n",
                _ => throw new NotSupportedException($"不支持的数据库类型 {DbType}。")
            };

            public string TableNamesSql => DbType switch
            {
                DbType.Sqlite => "SELECT name FROM sqlite_master WHERE type = 'table'",
                DbType.PostgreSQL => "SELECT tablename FROM pg_catalog.pg_tables WHERE schemaname = current_schema()",
                DbType.MySql or DbType.MySqlConnector => "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'",
                DbType.SqlServer => "SELECT t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE s.name = SCHEMA_NAME()",
                DbType.Oracle => "SELECT TABLE_NAME FROM USER_TABLES",
                _ => throw new NotSupportedException($"不支持的数据库类型 {DbType}。")
            };

            public string ConstraintNamesSql => DbType switch
            {
                DbType.Sqlite => "SELECT name FROM sqlite_master WHERE type = 'trigger' AND tbl_name = @n",
                DbType.PostgreSQL => """
                    SELECT k.conname FROM pg_catalog.pg_constraint k
                    JOIN pg_catalog.pg_class t ON t.oid = k.conrelid
                    JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
                    WHERE n.nspname = current_schema() AND t.relname = @n
                    """,
                DbType.MySql or DbType.MySqlConnector => "SELECT constraint_name FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND table_name = @n",
                DbType.SqlServer => """
                    SELECT k.name FROM sys.check_constraints k
                    JOIN sys.tables t ON t.object_id = k.parent_object_id
                    JOIN sys.schemas s ON s.schema_id = t.schema_id
                    WHERE s.name = SCHEMA_NAME() AND t.name = @n
                    """,
                DbType.Oracle => "SELECT CONSTRAINT_NAME FROM USER_CONSTRAINTS WHERE TABLE_NAME = :n",
                _ => throw new NotSupportedException($"不支持的数据库类型 {DbType}。")
            };

            public string Boolean(bool value) => value ? _true : _false;

            // 不写 COLUMN：SQL Server、Oracle 不认，其它库可省；DEFAULT 在 NOT NULL 前是 Oracle 唯一认的顺序。
            // SQL Server 给可空列加默认值时不回填旧行，要 WITH VALUES。
            public string AddColumn(string table, string column, string type, string? defaultValue, bool notNull)
            {
                if (notNull && defaultValue == null)
                    throw new ArgumentException($"{table}.{column} 不可空，必须给默认值回填旧行。", nameof(defaultValue));
                var sql = $"ALTER TABLE {Identifier(table)} ADD {Identifier(column)} {type}";
                if (defaultValue != null) sql += " DEFAULT " + defaultValue;
                if (notNull) sql += " NOT NULL";
                else if (defaultValue != null) sql += _fillNullableDefault;
                return sql;
            }

            public string DropColumn(string table, string column)
                => $"ALTER TABLE {Identifier(table)} DROP COLUMN {Identifier(column)}";

            public string DropIndex(string table, string indexName) => DbType switch
            {
                DbType.SqlServer or DbType.MySql or DbType.MySqlConnector =>
                    $"DROP INDEX {Quote(PhysicalName(indexName))} ON {Identifier(table)}",
                _ => $"DROP INDEX {Identifier(indexName)}"
            };

            public string OrderByDirection(bool descending) => DbType switch
            {
                DbType.PostgreSQL or DbType.Oracle => descending ? "DESC NULLS LAST" : "ASC NULLS FIRST",
                _ => descending ? "DESC" : "ASC"
            };

            public string ByteOrderedText(int maxBytes) => DbType switch
            {
                DbType.SqlServer => $"varchar({maxBytes}) COLLATE Latin1_General_100_BIN2_UTF8",
                DbType.Oracle => $"varchar2({maxBytes} byte)",
                DbType.MySql or DbType.MySqlConnector => $"varbinary({maxBytes})",
                DbType.PostgreSQL => $"varchar({maxBytes}) COLLATE \"C\"",
                _ => $"varchar({maxBytes})"
            };

            public string MillisecondTime => DbType switch
            {
                DbType.SqlServer => "datetime2(3)",
                DbType.MySql or DbType.MySqlConnector => "datetime(3)",
                DbType.PostgreSQL or DbType.Oracle => "timestamp(3)",
                _ => "datetime"
            };

            // 列不带时区、存的是 UTC 墙上时间；Kind 设成 Unspecified，Npgsql 才按 timestamp 绑定，不经会话时区换算
            public object TimeValue(DateTime value)
                => DbType == DbType.Sqlite
                    ? value.ToString(SqliteTimeFormat, System.Globalization.CultureInfo.InvariantCulture)
                    : DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

            public System.Data.DbType TimeDbType => DbType == DbType.Sqlite ? System.Data.DbType.String : System.Data.DbType.DateTime2;

            public string? DefaultColumnType(Type clrType)
            {
                var underlying = Nullable.GetUnderlyingType(clrType) ?? clrType;
                if (underlying == typeof(string) && DbType == DbType.SqlServer)
                    return "nvarchar";
                // MySQL 的 datetime 默认到秒且四舍五入（.500s 会进位到下一秒，导致刚写入的到期时间变成“未来”）；统一用毫秒精度 datetime(3)。
                if (underlying == typeof(DateTime) && DbType is DbType.MySql or DbType.MySqlConnector)
                    return "datetime(3)";
                return null;
            }
        }
    }
}

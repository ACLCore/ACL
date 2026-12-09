using SqlSugar;

namespace ACLPlugins.Data.Dialects
{
    /// <summary>
    /// 一种库的 SQL 写法：物理名、引号、字面量、DDL。手写 SQL 只从这里取，不自己判断 <see cref="DbType"/>（设计决定 0004）。
    /// </summary>
    public interface ISqlDialect
    {
        DbType DbType { get; }

        /// <summary>实体映射里的表名、列名、索引名在这个库里的物理名。单个词不组词，是保留字则末尾加下划线；多个词在单词之间加下划线。大小写按配置 Database:IdentifierCase，没写时用大写。建、查、改、删用同一个名字。</summary>
        string PhysicalName(string name);

        /// <summary>给已是物理名的一段标识符加引号。</summary>
        string Quote(string physicalName);

        /// <summary>映射名转物理名并加引号；带点的按段处理（表.列）。</summary>
        string Identifier(string name);

        /// <summary>这个名字的表在不在。参数 <c>n</c> 是当前物理名。比较用库自己的等号。</summary>
        string TableExistsSql { get; }

        /// <summary>这张表上的列名。参数 <c>n</c> 是目录里的表名，不再转换。</summary>
        string ColumnNamesSql { get; }

        /// <summary>这张表上的索引名。参数 <c>n</c> 是物理表名。</summary>
        string IndexNamesSql { get; }

        /// <summary>当前库里的表名，按存下来的名字返回。</summary>
        string TableNamesSql { get; }

        /// <summary>这张表上的约束名。参数 <c>n</c> 是物理表名。</summary>
        string ConstraintNamesSql { get; }

        /// <summary>与实体 bool 列类型对应的字面量。</summary>
        string Boolean(bool value);

        /// <summary>
        /// 给已有表加一列。给了默认值时旧行按它回填（可空列也回填）；<paramref name="notNull"/> 时必须给默认值。
        /// </summary>
        string AddColumn(string table, string column, string type, string? defaultValue, bool notNull);

        /// <summary>删除已有表上的一列。列上的索引要先删。</summary>
        string DropColumn(string table, string column);

        /// <summary>删除指定表上的索引。</summary>
        string DropIndex(string table, string indexName);

        /// <summary>排序方向子句（统一各库 NULL 位置：升序在前、降序在后）。</summary>
        string OrderByDirection(bool descending);

        /// <summary>未显式指定 <c>[Column(TypeName)]</c> 时，该 CLR 类型在本库应使用的列类型（无需覆盖时返回 null）。</summary>
        string? DefaultColumnType(System.Type clrType);

        /// <summary>
        /// 最多 <paramref name="maxBytes"/> 个 UTF-8 字节、按字节比较的文本列类型：五个库同一排序，不随库的默认排序规则变。
        /// MySQL 存 varbinary（utf8mb4 的 varchar 按每字 4 字节算索引键，长文本建不了索引）。
        /// </summary>
        string ByteOrderedText(int maxBytes);

        /// <summary>UTC、毫秒精度的时间列类型。</summary>
        string MillisecondTime { get; }

        /// <summary>
        /// 手写 SQL 里绑定到 <see cref="MillisecondTime"/> 列的参数值。SQLite 存定长毫秒文本（<see cref="SqlDialectFactory.SqliteTimeFormat"/>），
        /// 否则驱动写的格式去尾零，等值和排序都会错。
        /// </summary>
        object TimeValue(System.DateTime value);

        /// <summary><see cref="TimeValue"/> 的参数类型（值为 NULL 时也要带上）。</summary>
        System.Data.DbType TimeDbType { get; }

        /// <summary>写进库文件、持久生效的设置，进程启动时执行一次。按连接生效的设置不能放这里。</summary>
        System.Collections.Generic.IReadOnlyList<string> DatabaseSettings { get; }
    }
}

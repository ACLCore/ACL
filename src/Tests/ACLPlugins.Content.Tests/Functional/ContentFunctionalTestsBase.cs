using System.Reflection;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using ACLPlugins.TestSupport;
using SqlSugar;

namespace ACLPlugins.Content.Tests.Functional;

/// <summary>
/// #39 功能用例的公共部分，继承 Grok 第 0 步的 <see cref="MultiDbTestBase"/>：每个库一个子类（见 ContentFunctionalCases.cs 末尾），
/// ACL_TEST_DB 不含该库时整类显示为 Skipped。内容内核（ContentTestHost）连到 MultiDbTestBase 为本测试建的独立库，
/// 在首次使用时才建，这样 SkipUnless 能先于建库生效。
/// </summary>
public abstract class ContentFunctionalTestsBase : MultiDbTestBase
{
    public const string Type = "Doc";

    protected ContentFunctionalTestsBase(DbType kind) : base(kind) { }

    private ContentTestHost? _host;
    private IServiceScope? _scope;

    protected ContentTestHost Host => _host ??= new ContentTestHost(ConnectionString, DbKind);
    protected IServiceScope Scope => _scope ??= Host.Provider.CreateScope();
    protected IServiceProvider Services => Scope.ServiceProvider;
    /// <summary>内容内核用的同一个客户端（同一库、同一连接、同一事务），而不是 MultiDbTestBase 自带的那个。</summary>
    protected new ISqlSugarClient Db => Services.GetRequiredService<ISqlSugarClient>();
    protected DbType Dialect => DbKind;

    protected virtual string EngineName => DbKind.ToString();

    private readonly List<IServiceScope> _sessionScopes = new();

    /// <summary>以某个组织/企业的普通用户开一次“请求”（库客户端过滤器和仓储会话一致），见 TestSession。</summary>
    protected IServiceScope SessionScope(string? org, string? enterprise)
    {
        var scope = Host.Provider.CreateSessionScope(org, enterprise);
        _sessionScopes.Add(scope);
        return scope;
    }

    /// <summary>默认请求和 ContentAs 开的各个用户请求的库客户端（抓 SQL 用）。</summary>
    protected IReadOnlyList<ISqlSugarClient> AllClients()
        => new[] { Db }.Concat(_sessionScopes.Select(s => s.ServiceProvider.GetRequiredService<ISqlSugarClient>())).ToList();

    /// <summary>以某个组织/企业的普通用户拿内容管理器。</summary>
    protected IContentManager ContentAs(string? org, string? enterprise)
        => SessionScope(org, enterprise).ServiceProvider.GetRequiredService<IContentManager>();

    public override void Dispose()
    {
        foreach (var s in _sessionScopes) s.Dispose();
        _scope?.Dispose();
        _host?.Dispose();
        base.Dispose();
    }

    /// <summary>原始 SQL 里的标识符按方言加引号，大小写与建表用的物理名一致（配置 Database:IdentifierCase）。</summary>
    protected string I(string name) => ACLPlugins.Data.Dialects.SqlDialectFactory.For(DbKind).Identifier(name);

    /// <summary>属性名在库里的物理列名。比对元数据时用这个，不跟声明时的大小写比。</summary>
    protected string P(string name) => ACLPlugins.Data.Dialects.SqlDialectFactory.For(DbKind).PhysicalName(name);

    protected async Task<IContentManager> ContentAsync()
    {
        var definitions = Services.GetRequiredService<IContentDefinitionManager>();
        await definitions.AlterPartDefinitionAsync(Type, part => part
            .WithField<TextField>("F", f => f.WithDisplayName("文本").Filterable())
            .WithField<NumericField>("N", f => f.WithDisplayName("数值").Filterable())
            .WithField<ContentPickerField>("Refs", f => f.WithDisplayName("引用").Filterable())
            .WithField<TextField>("Note", f => f.WithDisplayName("备注")));
        await definitions.AlterTypeDefinitionAsync(Type, t => t.DisplayedAs("文档").Creatable().Listable().WithPart(Type));
        return Services.GetRequiredService<IContentManager>();
    }

    protected static async Task<ContentItem> SaveAsync(IContentManager content, string code, string? f = null,
        decimal? n = null, string[]? refs = null, string? note = null)
    {
        var item = await content.NewAsync(Type);
        item.Code = code;
        item.Name = code;
        item.Alter<ContentPart>(Type, part =>
        {
            if (f != null) part.Alter<TextField>("F", x => x.Text = f);
            if (n != null) part.Alter<NumericField>("N", x => x.Value = n);
            if (refs != null) part.Alter<ContentPickerField>("Refs", x => x.Codes = refs);
            if (note != null) part.Alter<TextField>("Note", x => x.Text = note);
        });
        await content.CreateAsync(item);
        return item;
    }

    /// <summary>记录 action 期间执行的全部 SQL（含参数名）。</summary>
    protected async Task<List<(string Sql, string[] Params)>> CaptureAsync(Func<Task> action)
    {
        var log = new List<(string, string[])>();
        // 默认请求和 ContentAs 开的各个用户请求都记
        var clients = AllClients();
        foreach (var c in clients)
            c.Aop.OnLogExecuting = (sql, ps) => log.Add((sql, ps?.Select(p => p.ParameterName).ToArray() ?? Array.Empty<string>()));
        try { await action(); }
        finally { foreach (var c in clients) c.Aop.OnLogExecuting = null; }
        return log;
    }

    protected List<string> Tables() => Db.DbMaintenance.GetTableInfoList(false).Select(t => t.Name).ToList();

    protected List<DbColumnInfo> Columns(string table) => Db.DbMaintenance.GetColumnInfosByTableName(table, false);

    protected bool Has(IEnumerable<DbColumnInfo> cols, string name) =>
        cols.Any(c => c.DbColumnName.Equals(P(name), StringComparison.OrdinalIgnoreCase));

    /// <summary>裁决后的唯一值表。</summary>
    protected const string ValueTable = "SYS_CONTENT_VALUE";

    /// <summary>四种值列，与 ContentTableSchemaTests 的命名一致。</summary>
    protected static readonly string[] TypedValueColumns = { "TextValue", "NumberValue", "Flag", "At" };

    /// <summary>值表约定的全部列，多一列少一列都算错。</summary>
    protected static readonly string[] ValueTableColumns =
        { "Id", "ItemId", "ContentType", "OrgId", "EnterpriseId", "FieldId", "Ordinal", "TextValue", "NumberValue", "Flag", "At" };

    protected bool SameCols(IEnumerable<string> actual, IEnumerable<string> expected)
        => actual.SequenceEqual(expected.Select(P), StringComparer.OrdinalIgnoreCase);

    /// <summary>非主键索引：名字 → (是否唯一, 按顺序的列)。直接查库的元数据，不依赖实体。</summary>
    protected Dictionary<string, (bool Unique, string[] Cols)> Indexes(string table)
    {
        table = Tables().FirstOrDefault(t => t.Equals(table, StringComparison.OrdinalIgnoreCase)) ?? table;
        var sql = DbKind switch
        {
            DbType.Sqlite => null,
            DbType.SqlServer => $"""
                SELECT i.name AS N, CAST(i.is_unique AS int) AS U, c.name AS C, ic.key_ordinal AS O
                FROM sys.indexes i
                JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(N'{table}') AND i.is_primary_key = 0 AND ic.key_ordinal > 0
                """,
            DbType.MySql => $"""
                SELECT INDEX_NAME AS N, CASE WHEN NON_UNIQUE = 0 THEN 1 ELSE 0 END AS U, COLUMN_NAME AS C, SEQ_IN_INDEX AS O
                FROM information_schema.statistics
                WHERE table_schema = DATABASE() AND table_name = '{table}' AND INDEX_NAME <> 'PRIMARY'
                """,
            DbType.PostgreSQL => $"""
                SELECT i.relname AS N, CASE WHEN ix.indisunique THEN 1 ELSE 0 END AS U, a.attname AS C, k.ord AS O
                FROM pg_index ix
                JOIN pg_class t ON t.oid = ix.indrelid
                JOIN pg_class i ON i.oid = ix.indexrelid
                CROSS JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord)
                JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
                WHERE t.relname = '{table}' AND NOT ix.indisprimary
                """,
            DbType.Oracle => $"""
                SELECT ui.INDEX_NAME AS N, CASE WHEN ui.UNIQUENESS = 'UNIQUE' THEN 1 ELSE 0 END AS U, uc.COLUMN_NAME AS C, uc.COLUMN_POSITION AS O
                FROM USER_INDEXES ui JOIN USER_IND_COLUMNS uc ON uc.INDEX_NAME = ui.INDEX_NAME
                WHERE ui.TABLE_NAME = '{table}'
                  AND ui.INDEX_NAME NOT IN (SELECT INDEX_NAME FROM USER_CONSTRAINTS WHERE CONSTRAINT_TYPE = 'P' AND INDEX_NAME IS NOT NULL)
                """,
            _ => throw new NotSupportedException(DbKind.ToString())
        };

        var rows = new List<(string N, bool U, string C, long O)>();
        if (sql == null)
        {
            foreach (var name in Db.Ado.SqlQuery<string>($"SELECT name FROM pragma_index_list('{table}') WHERE origin <> 'pk'"))
            {
                var unique = Db.Ado.GetInt($"SELECT \"unique\" FROM pragma_index_list('{table}') WHERE name = '{name}'") == 1;
                foreach (var dr in Db.Ado.GetDataTable($"SELECT seqno, name FROM pragma_index_info('{name}')").Rows.Cast<System.Data.DataRow>())
                    rows.Add((name, unique, (string)dr["name"], Convert.ToInt64(dr["seqno"])));
            }
        }
        else
        {
            foreach (var dr in Db.Ado.GetDataTable(sql).Rows.Cast<System.Data.DataRow>())
                rows.Add((Convert.ToString(dr["N"])!, Convert.ToInt32(dr["U"]) == 1, Convert.ToString(dr["C"])!, Convert.ToInt64(dr["O"])));
        }

        return rows.GroupBy(r => r.N, StringComparer.OrdinalIgnoreCase).ToDictionary(
            g => g.Key,
            g => (g.First().U, g.OrderBy(r => r.O).Select(r => r.C).ToArray()),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>新结构的值索引表：SYS_CONTENT_ 开头，带 ItemId + FieldId + Ordinal。</summary>
    protected List<string> NewIndexTables() => Tables()
        .Where(t => t.StartsWith("SYS_CONTENT_", StringComparison.OrdinalIgnoreCase))
        .Where(t => { var c = Columns(t); return Has(c, "ItemId") && Has(c, "FieldId") && Has(c, "Ordinal"); })
        .ToList();

    /// <summary>所有带 ItemId 的内容索引表（新旧都算）。</summary>
    protected List<string> AllIndexTables() => Tables()
        .Where(t => t.StartsWith("SYS_CONTENT_", StringComparison.OrdinalIgnoreCase)
                    && !t.Equals("SYS_CONTENT_ITEM", StringComparison.OrdinalIgnoreCase))
        .Where(t => Has(Columns(t), "ItemId"))
        .ToList();

    /// <summary>某条内容在文本索引里的值：多值字段在值表 TextValue，单值字段在模型索引表的 T{字段 Id} 列（设计决定 0006）。</summary>
    protected List<string> TextIndex(long itemId) => IndexValues<string>(itemId, "TextValue", 'T');

    protected List<decimal> NumberIndex(long itemId) => IndexValues<decimal>(itemId, "NumberValue", 'N');

    /// <summary>模型索引表（SYS_CONTENT_IX_{模型 Id}）。</summary>
    protected List<string> TypeIndexTables() => Tables()
        .Where(t => t.StartsWith("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase)).ToList();

    private List<T> IndexValues<T>(long itemId, string valueColumn, char kind)
    {
        var sources = TypeIndexTables()
            .SelectMany(t => Columns(t).Select(c => c.DbColumnName)
                .Where(c => char.ToUpperInvariant(c[0]) == kind && c.Skip(1).All(char.IsDigit) && c.Length > 1)
                .Select(c => (Table: t, Column: c)))
            .Prepend((Table: ValueTable, Column: valueColumn));
        return sources.SelectMany(s => Db.Ado.SqlQuery<T>(
            $"SELECT {I(s.Column)} FROM {I(s.Table)} WHERE {I("ItemId")} = @id AND {I(s.Column)} IS NOT NULL", new { id = itemId })).ToList();
    }

    protected int IndexRowCount(long itemId) =>
        AllIndexTables().Sum(t => Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(t)} WHERE {I("ItemId")} = @id", new { id = itemId }));

    protected string DataJson(long id) => Db.Ado.GetString($"SELECT {I("DataJson")} FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Id")} = @id", new { id });

    /// <summary>DataJson 里某个顶层字段的原文（JSON 会把非 ASCII 转义成 \uXXXX，所以先解析再比较）。</summary>
    protected string? JsonField(long id, string field)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(DataJson(id))?[field];
        return node is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var s) ? s
            : node is System.Text.Json.Nodes.JsonObject o && o["Text"] is { } t ? t.GetValue<string>() : node?.ToJsonString();
    }

    /// <summary>直接改库里一行的组织（内容行和它在模型索引表里的行），模拟别的组织写入的数据。</summary>
    protected void SetScope(long id, string org, string enterprise)
    {
        Db.Ado.ExecuteCommand($"UPDATE {I("SYS_CONTENT_ITEM")} SET {I("OrgId")} = @org, {I("EnterpriseId")} = @ent WHERE {I("Id")} = @id", new { org, ent = enterprise, id });
        foreach (var table in TypeIndexTables())
            Db.Ado.ExecuteCommand($"UPDATE {I(table)} SET {I("OrgId")} = @org, {I("EnterpriseId")} = @ent WHERE {I("ItemId")} = @id", new { org, ent = enterprise, id });
    }

    /// <summary>新 API 还没有时不编译失败：按名字设置可选的 init 属性（如 IncludeTotal）。</summary>
    protected static ContentListQuery With(ContentListQuery q, string property, object value)
    {
        var p = typeof(ContentListQuery).GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
        p?.SetValue(q, value);
        return q;
    }

    protected static byte[] Utf8(string s) => System.Text.Encoding.UTF8.GetBytes(s);

    /// <summary>可改组织的会话，供 S1-T08 用。</summary>
    public sealed class MutableUser : ICurrentUserService
    {
        public string? Org { get; set; } = "ORG1";
        public string? Enterprise { get; set; }
        public string UserId => "u1";
        public string UserName => "u1";
        public bool IsAdmin => false;
        public string? OrgId => Org;
        public string? EnterpriseId => Enterprise;
        public Task<bool> HasPermissionAsync(string permissionCode) => Task.FromResult(true);
        public Task<HashSet<string>> GetGrantedPermissionsAsync() => Task.FromResult(new HashSet<string>());
        public void InvalidatePermissions(string? userId = null) { }
    }
}

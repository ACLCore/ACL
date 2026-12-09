using ACLPlugins.Tests;
using System.Security.Claims;
using System.Text.RegularExpressions;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Content.Tests.Functional;
using ACLPlugins.Core.Content;
using ACLPlugins.Data;
using ACLPlugins.Data.Services;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests.Isolation;

/// <summary>
/// 内容模块多租户/组织隔离测试用例基类：验证全局 <c>*</c> 规则、会话组织强制取值、缺组织拒绝及 GetById/Remove 隔离。
/// 测试数据统一通过系统会话准备，避免依赖被测过滤行为。
/// </summary>
public abstract class ContentIsolationCases : ContentFunctionalTestsBase
{

        private static async Task AssertOutOfScopeAsync(Func<Task> act)
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(act);
            var name = ex.GetType().Name;
            Assert.True(name is "ForbiddenException" or "OrgScopeViolationException", $"越权抛了 {ex.GetType().FullName}：{ex.Message}");
            if (name == "ForbiddenException")
                Assert.Equal("FORBIDDEN", ex.GetType().GetProperty("Code")?.GetValue(ex) as string);
        }
    protected ContentIsolationCases(DbType kind) : base(kind) { }

    private const string Star = "*";

    // 以该用户登录的一次请求：库客户端的过滤器和内容管理器的会话来自同一个 TestSession
    private IContentManager Session(MutableUser user) => ContentAs(user.Org, user.Enterprise);

    private static MutableUser User(string? org, string? enterprise = "E1") => new() { Org = org, Enterprise = enterprise };

    private sealed record Seed(ContentItem Own, ContentItem Other, ContentItem Global, ContentItem OtherEnterprise);

    /// <summary>ORG1/E1 一行、ORG2/E1 一行、'*'/'*' 一行、ORG1/E2 一行，F 字段都是 "same"。</summary>
    private async Task<Seed> SeedAsync()
    {
        var content = await ContentAsync();
        ContentItem own, other, global, otherEnt;
        using (DataAuthContext.LoadAll("准备数据：先按系统会话写四行，再用 SetScope 落到各组织"))
        {
            own = await SaveAsync(content, "OWN", f: "same");
            other = await SaveAsync(content, "OTHER", f: "same");
            global = await SaveAsync(content, "GLOBAL", f: "same");
            otherEnt = await SaveAsync(content, "OTHERENT", f: "same");
        }
        SetScope(own.Id, "ORG1", "E1");
        SetScope(other.Id, "ORG2", "E1");
        SetScope(global.Id, Star, Star);
        SetScope(otherEnt.Id, "ORG1", "E2");
        return new Seed(own, other, global, otherEnt);
    }

    private string? OrgOf(long id) => Db.Ado.SqlQuery<string>($"SELECT {I("OrgId")} FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Id")} = @id", new { id }).FirstOrDefault();
    private string? EntOf(long id) => Db.Ado.SqlQuery<string>($"SELECT {I("EnterpriseId")} FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Id")} = @id", new { id }).FirstOrDefault();
    private int ItemCount() => Db.Ado.GetInt($"SELECT COUNT(1) FROM {I("SYS_CONTENT_ITEM")}");

    /// <summary>一行内容在库里的全部可见状态：内容行（OrgId/EnterpriseId/IsDeleted/DataJson）+ 各索引表里该行的全部行。</summary>
    private string Snapshot(long id)
    {
        var item = Db.Ado.GetDataTable(
            $"SELECT {I("OrgId")}, {I("EnterpriseId")}, {I("IsDeleted")}, {I("DataJson")} FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Id")} = @id", new { id });
        var parts = new List<string> { "rows=" + item.Rows.Count };
        foreach (System.Data.DataRow r in item.Rows) parts.Add(string.Join("|", r.ItemArray));
        foreach (var t in AllIndexTables().OrderBy(t => t, StringComparer.Ordinal))
        {
            var rows = Db.Ado.GetDataTable($"SELECT * FROM {I(t)} WHERE {I("ItemId")} = @id", new { id }).Rows.Cast<System.Data.DataRow>()
                .Select(r => string.Join("|", r.ItemArray)).OrderBy(x => x, StringComparer.Ordinal);
            parts.Add(t + ":" + string.Join(";", rows));
        }
        return string.Join("\n", parts);
    }

    private static async Task<string[]> Codes(IContentManager content) =>
        (await content.ListPageAsync(Type, new ContentListQuery { Take = 100 })).Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray();

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "ACLPlugins.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("找不到仓库根目录（ACLPlugins.slnx）");
    }

    private ContentItemRecord RawRecord(long id, string? org, string? ent) => new()
    {
        Id = id, ETag = "1", CreatedAt = DateTime.UtcNow, CreatedBy = "t", UpdatedAt = DateTime.UtcNow, UpdatedBy = "t",
        ContentType = Type, Code = "RAW" + id, Name = "raw", OrgId = org!, EnterpriseId = ent!, DataJson = "{}"
    };

    // ---------- I01 ----------
    [SkippableFact]
    public async Task I01_Schema_OrgId_EnterpriseId_AreNotNull()
    {
        await ContentAsync();
        var tables = new[] { "SYS_CONTENT_ITEM" }.Concat(AllIndexTables()).ToList();
        var problems = new List<string>();
        foreach (var t in tables)
        {
            var cols = Columns(t);
            foreach (var name in new[] { "OrgId", "EnterpriseId" })
            {
                var c = cols.FirstOrDefault(x => x.DbColumnName.Equals(P(name), StringComparison.OrdinalIgnoreCase));
                if (c == null) { if (t == "SYS_CONTENT_ITEM") problems.Add($"{t}.{name} 不存在"); continue; }
                if (c.IsNullable) problems.Add($"{t}.{name} 可空");
            }
        }
        Assert.True(problems.Count == 0, string.Join("；", problems));
    }

    // ---------- I02 ----------
    [SkippableFact]
    public async Task I02_Insert_EmptyOrNullOrg_IsRejected()
    {
        await ContentAsync();
        var control = Db.Insertable(RawRecord(9_000_001, "ORG1", "E1")).ExecuteCommand(); // 对照：正常值必须能写
        Assert.Equal(1, control);
        var cases = new (string Label, string? Org, string? Ent)[]
        {
            ("OrgId=''", "", "E1"), ("OrgId=NULL", null, "E1"), ("EnterpriseId=''", "ORG1", ""), ("EnterpriseId=NULL", "ORG1", null)
        };
        long id = 9_000_010;
        foreach (var c in cases)
        {
            var rowId = id++;
            // 必须由数据库约束（NOT NULL / CHECK）拒绝：异常链上要有 DbException（Developers 的共享断言）
            DbAssert.AssertDbConstraintViolation(() => Db.Insertable(RawRecord(rowId, c.Org, c.Ent)).ExecuteCommand());
        }
    }

    // I03 / I04：见 Developers 的 S1_T08_Session_Without_Org_Is_Rejected，这里不重复。

    // ---------- I05 ----------
    [SkippableFact]
    public async Task I05_Global_VisibleToAllOrgs()
    {
        var s = await SeedAsync();
        var a = await Codes(Session(User("ORG1")));
        var b = await Codes(Session(User("ORG2")));
        Assert.Contains("GLOBAL", a);
        Assert.Contains("GLOBAL", b);
        Assert.DoesNotContain("OTHER", a);   // ORG2 的行不进 ORG1
        Assert.DoesNotContain("OWN", b);     // ORG1 的行不进 ORG2
    }

    // ---------- I06 ----------
    [SkippableFact]
    public async Task I06_Global_WritableOnlyBySystemSession()
    {
        var s = await SeedAsync();
        var user = Session(User("ORG1"));
        var before = Snapshot(s.Global.Id);

        // 全局行对本组织可见（I05），所以能读到；但改、删都必须按越权拒绝，库里一行不变
        var loaded = await user.GetByIdAsync(s.Global.Id);
        Assert.NotNull(loaded);
        loaded!.Alter<ContentPart>(Type, p => p.Alter<ACLPlugins.Content.Fields.TextField>("F", f => f.Text = "hijack"));
        await AssertOutOfScopeAsync(() => user.UpdateAsync(loaded));
        Assert.Equal(before, Snapshot(s.Global.Id));

        await AssertOutOfScopeAsync(() => user.RemoveAsync(loaded));
        Assert.Equal(before, Snapshot(s.Global.Id));

        // 系统会话写全局：落库就是 '*'
        using (DataAuthContext.LoadAll("系统会话写全局：落库就是 '*'"))
        {
            var sys = await ContentAsync();
            var item = await sys.NewAsync(Type);
            item.Code = "SYSG"; item.Name = "SYSG"; item.OrgId = Star; item.EnterpriseId = Star;
            await sys.CreateAsync(item);
            Assert.Equal(Star, OrgOf(item.Id));
            Assert.Equal(Star, EntOf(item.Id));
        }
    }

    // ---------- I07 ----------
    [SkippableFact]
    public async Task I07_Client_CannotSendStar()
    {
        var s = await SeedAsync();
        var user = Session(User("ORG1"));
        var item = await user.NewAsync(Type);
        item.Code = "FAKESTAR"; item.Name = "x"; item.OrgId = Star; item.EnterpriseId = Star;
        var before = ItemCount();
        var indexBefore = AllIndexTables().Sum(t => Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(t)}"));
        // 客户端给了 '*'（与会话不同的组织）=> 越权拒绝，且库里什么都不写（与 I08 同一裁决）
        await AssertOutOfScopeAsync(() => user.CreateAsync(item));
        Assert.Equal(before, ItemCount());
        Assert.Equal(0, Db.Ado.GetInt($"SELECT COUNT(1) FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Code")} = 'FAKESTAR'"));
        Assert.Equal(indexBefore, AllIndexTables().Sum(t => Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(t)}")));
        // 列表查询：客户端带组织或企业，不管值是 '*'、自己的还是别人的，一律拒绝（范围只来自会话）
        foreach (var org in new[] { Star, "ORG1", "ORG2" })
            await AssertOutOfScopeAsync(() => user.ListPageAsync(Type, new ContentListQuery { OrgId = org, Take = 100 }));
        foreach (var ent in new[] { Star, "E1", "E2" })
            await AssertOutOfScopeAsync(() => user.ListPageAsync(Type, new ContentListQuery { EnterpriseId = ent, Take = 100 }));
    }

    // ---------- I08 ----------
    [SkippableFact]
    public async Task I08_Client_OrgId_IsRejected()
    {
        var s = await SeedAsync();
        var user = Session(User("ORG1"));
        var before = ItemCount();
        var item = await user.NewAsync(Type);
        item.Code = "SPOOF"; item.Name = "x"; item.OrgId = "ORG2"; item.EnterpriseId = "X";
        var indexBefore = AllIndexTables().Sum(t => Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(t)}"));
        // dr eggbot：客户端给了别的组织/企业 => 拒绝，且库里什么都不写
        await AssertOutOfScopeAsync(() => user.CreateAsync(item));
        Assert.Equal(before, ItemCount());
        Assert.Equal(0, Db.Ado.GetInt($"SELECT COUNT(1) FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Code")} = 'SPOOF'"));
        Assert.Equal(indexBefore, AllIndexTables().Sum(t => Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(t)}")));

        // 查询里传别的组织 => 同样拒绝，不是静默忽略
        await AssertOutOfScopeAsync(() => user.ListPageAsync(Type, new ContentListQuery { OrgId = "ORG2", Take = 100 }));

        // 控制器不该再有 orgId / enterpriseId 参数
        var controller = Path.Combine(RepoRoot(), "Modules", "Core", "ACLPlugins.Core.Foundation", "Content", "Controllers", "ContentController.cs");
        var hits = File.ReadAllLines(controller).Select((l, n) => (l, n: n + 1))
            .Where(x => Regex.IsMatch(x.l, @"\bstring\??\s+(orgId|enterpriseId)\b", RegexOptions.IgnoreCase))
            .Select(x => $"ContentController.cs:{x.n}").ToList();
        Assert.True(hits.Count == 0, "控制器仍接收客户端组织参数：" + string.Join("，", hits));
    }

    // ---------- I09 ----------
    [SkippableFact]
    public async Task I09_RealOrg_WithCodeStar_CannotBeCreated()
    {
        RequireDb();
        Db.CodeFirst.InitTables(typeof(SysOrg), typeof(SysUserOrg), typeof(SysUserGroup));
        // 以全局管理员身份走保存规则（排除“没权限”这类与 '*' 无关的拒绝）
        var sp = new AdminProvider(Services);
        // 对照：正常编码能过保存规则
        await SysOrgRules.OnSavingAsync(new SysOrg { OrgCode = "C01", OrgName = "公司", OrgType = OrgType.Company, ParentId = 0 }, DataAction.Insert, sp);
        // SysOrgRules 的拒绝一律是 InvalidOperationException（见 SysOrg.cs 的组织树规则），这里要求同一类型，不接受别的异常
        await BusinessThrowAssert.ThrowsAsync(() =>
            SysOrgRules.OnSavingAsync(new SysOrg { OrgCode = Star, OrgName = "伪全局", OrgType = OrgType.Company, ParentId = 0 }, DataAction.Insert, sp), "InvalidRequestException", "INVALID_REQUEST");
    }

    private sealed class AdminProvider(IServiceProvider inner) : IServiceProvider
    {
        private readonly AdminUser _admin = new();
        public object? GetService(Type t) => t == typeof(ICurrentUserService) ? _admin : inner.GetService(t);
    }

    private sealed class AdminUser : ICurrentUserService
    {
        public string UserId => "admin";
        public string UserName => "admin";
        public bool IsAdmin => true;
        public string? OrgId => "ORG1";
        public string? EnterpriseId => "E1";
        public Task<bool> HasPermissionAsync(string permissionCode) => Task.FromResult(true);
        public Task<HashSet<string>> GetGrantedPermissionsAsync() => Task.FromResult(new HashSet<string> { "*" });
        public void InvalidatePermissions(string? userId = null) { }
    }

    // ---------- I10 ----------
    [SkippableFact]
    public async Task I10_Count_CrossOrg_CountsOwnPlusGlobal()
    {
        var s = await SeedAsync();
        var page = await Session(User("ORG1", "E1")).ListPageAsync(Type, new ContentListQuery { Take = 100 });
        Assert.Equal(2, page.Total); // OWN + GLOBAL
    }

    // ---------- I11 ----------
    [SkippableFact]
    public async Task I11_Count_CrossEnterprise_Isolated()
    {
        var s = await SeedAsync();
        var e1 = await Session(User("ORG1", "E1")).ListPageAsync(Type, new ContentListQuery { Take = 100 });
        var e2 = await Session(User("ORG1", "E2")).ListPageAsync(Type, new ContentListQuery { Take = 100 });
        Assert.DoesNotContain(e1.Items, i => i.Code == "OTHERENT");
        Assert.Equal(new[] { "GLOBAL", "OTHERENT" }, e2.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray());
        Assert.Equal(2, e2.Total);
    }

    // ---------- I12 ----------
    [SkippableFact]
    public async Task I12_GetById_OtherOrg_ReturnsNull()
    {
        var s = await SeedAsync();
        var user = Session(User("ORG1"));
        Assert.NotNull(await user.GetByIdAsync(s.Own.Id));     // 对照
        Assert.Null(await user.GetByIdAsync(s.Other.Id));
        Assert.Null(await user.GetByIdAsync(s.OtherEnterprise.Id));
    }

    // ---------- I13 ----------
    [SkippableFact]
    public async Task I13_Remove_OtherOrg_NoEffect()
    {
        var s = await SeedAsync();
        Assert.True(IndexRowCount(s.Other.Id) > 0, "准备数据：ORG2 行应有索引行");
        var before = Snapshot(s.Other.Id);
        var user = Session(User("ORG1"));
        var target = s.Other; // 客户端拿着别的组织的 Id 来删，还把 OrgId 改成自己的
        target.OrgId = "ORG1";
        await AssertOutOfScopeAsync(() => user.RemoveAsync(target));
        Assert.Equal(before, Snapshot(s.Other.Id));
        Assert.Equal("ORG2", OrgOf(s.Other.Id));
    }

    // ---------- I19 ----------
    /// <summary>
    /// 改/删别的组织的行，和改/删根本不存在的 Id，对调用方必须完全一样（同一异常类型、同一消息），
    /// 否则可以按 Id 探测别的组织有哪些行。HTTP 层不在 Content.Tests 里，状态码一致由控制器测试另管。
    /// </summary>
    [SkippableFact]
    public async Task I19_Remove_And_Update_OtherOrg_Indistinguishable_From_Missing()
    {
        const string expected = "记录不存在或不在你的数据范围内";
        var s = await SeedAsync();
        var user = Session(User("ORG1"));
        var otherBefore = Snapshot(s.Other.Id);

        ContentItem Ghost()
        {
            var g = new ContentItem { Id = 987_654_321_012L, ContentType = Type, Code = "GHOST", Name = "GHOST", ETag = "1", OrgId = "ORG1", EnterpriseId = "E1" };
            return g;
        }

        // 删
        var removeMissing = await Record.ExceptionAsync(() => user.RemoveAsync(Ghost()));
        var removeOther = await Record.ExceptionAsync(() => user.RemoveAsync(s.Other));
        Assert.NotNull(removeMissing);
        Assert.NotNull(removeOther);
        Assert.Equal(removeOther!.GetType(), removeMissing!.GetType());
        Assert.Equal(removeOther.Message, removeMissing.Message);
        Assert.Equal(expected, removeMissing.Message.TrimEnd('。'));

        // 改
        var otherLoaded = s.Other;
        otherLoaded.Alter<ContentPart>(Type, p => p.Alter<ACLPlugins.Content.Fields.TextField>("F", f => f.Text = "probe"));
        var ghost = Ghost();
        ghost.Alter<ContentPart>(Type, p => p.Alter<ACLPlugins.Content.Fields.TextField>("F", f => f.Text = "probe"));
        var updateMissing = await Record.ExceptionAsync(() => user.UpdateAsync(ghost));
        var updateOther = await Record.ExceptionAsync(() => user.UpdateAsync(otherLoaded));
        Assert.NotNull(updateMissing);
        Assert.NotNull(updateOther);
        Assert.Equal(updateOther!.GetType(), updateMissing!.GetType());
        Assert.Equal(updateOther.Message, updateMissing.Message);
        Assert.Equal(expected, updateMissing.Message.TrimEnd('。'));

        Assert.Equal(otherBefore, Snapshot(s.Other.Id));
    }

    // ---------- I14 ----------
    [SkippableFact]
    public async Task I14_IndexQuery_OtherOrgValue_NotMatched()
    {
        var s = await SeedAsync();
        var page = await Session(User("ORG1", "E1")).ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "same", Take = 100 });
        Assert.Equal(new[] { "GLOBAL", "OWN" }, page.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray());
    }

    // ---------- I15（另一半见 S1_T09） ----------
    [SkippableFact]
    public async Task I15_Filter_Sql_UsesInSessionAndStar()
    {
        var s = await SeedAsync();
        var user = Session(User("ORG1", "E1"));
        var log = new List<(string Sql, object?[] Values)>();
        // 用户请求走自己的库客户端（TestSession），全部客户端都记
        var clients = AllClients();
        foreach (var c in clients)
            c.Aop.OnLogExecuting = (sql, ps) => log.Add((sql, ps?.Select(p => p.Value).ToArray() ?? Array.Empty<object?>()));
        try { await user.ListPageAsync(Type, new ContentListQuery { Take = 25 }); }
        finally { foreach (var c in clients) c.Aop.OnLogExecuting = null; }
        var page = log.Where(l => l.Sql.Contains("SYS_CONTENT_ITEM", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.NotEmpty(page);
        Assert.All(page, l =>
        {
            Assert.True(l.Values.Any(v => Equals(v, "ORG1")) || l.Sql.Contains("'ORG1'"), "列表 SQL 没有带会话组织：" + l.Sql);
            Assert.True(l.Values.Any(v => Equals(v, Star)) || l.Sql.Contains("'*'"), "列表 SQL 没有带 '*'：" + l.Sql);
        });
    }

    // ---------- I16 ----------
    [SkippableFact]
    public async Task I16_Global_And_Real_Distinguishable()
    {
        await ContentAsync();
        // 用正常路径写：普通会话一行、系统会话一行（不 SetScope）
        await SaveAsync(Session(User("ORG1", "E1")), "U1", f: "x");
        using (DataAuthContext.LoadAll("用正常路径写：普通会话一行、系统会话一行（不 SetScope）"))
            await SaveAsync(await ContentAsync(), "SYS1", f: "x");
        var bad = new List<string>();
        foreach (var t in new[] { "SYS_CONTENT_ITEM" }.Concat(AllIndexTables()))
        {
            var cols = Columns(t);
            foreach (var c in new[] { "OrgId", "EnterpriseId" }.Where(c => Has(cols, c)))
            {
                var n = Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(t)} WHERE {I(c)} IS NULL OR {I(c)} = ''");
                if (n > 0) bad.Add($"{t}.{c} 有 {n} 行 ''/NULL");
            }
        }
        Assert.True(bad.Count == 0, string.Join("；", bad));
    }

    // ---------- I17 ----------
    private static readonly System.Text.RegularExpressions.Regex BypassHit = new(@"ClearFilter\s*(\(|<(?!\s*ISoftDelete\s*>))");
    private static readonly System.Text.RegularExpressions.Regex MemberDecl = new(@"^\s*(public|private|protected|internal)\b[^=;]*?(\w+)\s*(<[^>]*>)?\s*\(");
    private static readonly System.Text.RegularExpressions.Regex QueryableOf = new(@"(?:Sub)?[Qq]ueryable<(\w+)>");

    /// <summary>扫描目录，返回 (文件:行, 键=路径 | 方法 | 实体)。</summary>
    private static List<(string At, string Key)> BypassHits(string root, string dir)
    {
        var sep = Path.DirectorySeparatorChar;
        var result = new List<(string, string)>();
        foreach (var f in Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}obj{sep}"))
                     .Where(f => !string.Equals(Path.GetFileName(f), "OrgScopeQueries.cs", StringComparison.Ordinal)))
        {
            var lines = File.ReadAllLines(f);
            var rel = Path.GetRelativePath(root, f).Replace('\\', '/');
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal) || !BypassHit.IsMatch(lines[i])) continue;
                var member = "?";
                for (var j = i; j >= 0; j--)
                {
                    var m = MemberDecl.Match(lines[j]);
                    if (m.Success) { member = m.Groups[2].Value; break; }
                }
                var entity = "?";
                for (var j = i; j >= Math.Max(0, i - 3); j--)
                {
                    var e = QueryableOf.Match(lines[j]);
                    if (e.Success) { entity = e.Groups[1].Value; break; }
                }
                result.Add(($"{rel}:{i + 1}", $"{rel} | {member} | {entity}"));
            }
        }
        return result;
    }

    /// <summary>
    /// 绕过组织过滤只能写在 OrgScopeQueries.cs（dr eggbot 裁定；规则本身在 OrgScope），没有 "// isolation-ok" 豁免。
    /// Framework/：不允许任何命中。Modules/：只允许 filter_bypass_baseline.txt 登记的旧命中，基线只减不增：
    /// 新命中 => 红；基线登记了但已不存在 => 红（删掉该行）。ClearFilter&lt;ISoftDelete&gt;() 只清软删除，不算。
    /// </summary>
    [SkippableFact]
    public void I17_FilterBypass_OnlyInOrgScope()
    {
        RequireDb();
        var root = RepoRoot();
        var problems = new List<string>();

        foreach (var h in BypassHits(root, "Framework").OrderBy(h => h.At, StringComparer.Ordinal))
            problems.Add("Framework 不允许：" + h.At);

        var baselinePath = Path.Combine(root, "Tests", "ACLPlugins.Content.Tests", "Isolation", "filter_bypass_baseline.txt");
        Assert.True(File.Exists(baselinePath), $"找不到基线 {baselinePath}");
        var baseline = File.ReadAllLines(baselinePath)
            .Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("#", StringComparison.Ordinal))
            .Select(l => string.Join(" | ", l.Split('|').Take(3).Select(p => p.Trim())))
            .GroupBy(k => k, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var found = BypassHits(root, "Modules");
        foreach (var g in found.GroupBy(h => h.Key, StringComparer.Ordinal))
        {
            baseline.TryGetValue(g.Key, out var allowed);
            foreach (var h in g.OrderBy(h => h.At, StringComparer.Ordinal).Skip(allowed))
                problems.Add("Modules 新增、未登记基线：" + h.At + "（" + h.Key + "）");
        }
        var foundCount = found.GroupBy(h => h.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        foreach (var (key, n) in baseline)
        {
            foundCount.TryGetValue(key, out var have);
            if (have < n) problems.Add($"基线已失效，请删除 {n - have} 行：{key}");
        }

        Assert.True(problems.Count == 0, $"OrgScopeQueries.cs 之外有绕过组织过滤的 ClearFilter（{problems.Count}）：\n" + string.Join("\n", problems));
    }

    // ---------- I20 ----------
    /// <summary>
    /// 保存时按差异写值行（dr eggbot 裁决）：读旧值行做对比，必须按这条内容的 Id 且带会话组织过滤；
    /// 值表的每条写命令也只针对这条内容；保存后别的组织的值行一行不动。
    /// </summary>
    [SkippableFact]
    public async Task I20_Diff_Save_Reads_Old_Values_By_Item_Under_Org_Filter_And_Leaves_Other_Org_Untouched()
    {
        var s = await SeedAsync();
        const string vt = "SYS_CONTENT_VALUE";
        // SetScope 只改了内容行，值行的组织也落到对应组织
        foreach (var (id, org, ent) in new[] { (s.Own.Id, "ORG1", "E1"), (s.Other.Id, "ORG2", "E1"), (s.Global.Id, Star, Star), (s.OtherEnterprise.Id, "ORG1", "E2") })
            Db.Ado.ExecuteCommand($"UPDATE {I(vt)} SET {I("OrgId")} = @org, {I("EnterpriseId")} = @ent WHERE {I("ItemId")} = @id", new { org, ent, id });
        var otherBefore = Snapshot(s.Other.Id);
        var otherEntBefore = Snapshot(s.OtherEnterprise.Id);
        var globalBefore = Snapshot(s.Global.Id);

        var user = Session(User("ORG1", "E1"));
        var loaded = (await user.GetByIdAsync(s.Own.Id))!;
        loaded.Alter<ContentPart>(Type, p => p.Alter<ACLPlugins.Content.Fields.TextField>("F", f => f.Text = "changed"));

        var log = new List<(string Sql, object?[] Values)>();
        var clients = AllClients();
        foreach (var c in clients)
            c.Aop.OnLogExecuting = (sql, ps) => log.Add((sql, ps?.Select(p => p.Value).ToArray() ?? Array.Empty<object?>()));
        try { await user.UpdateAsync(loaded); }
        finally { foreach (var c in clients) c.Aop.OnLogExecuting = null; }

        bool HasValue(object?[] vals, string sql, object v) =>
            vals.Any(x => x != null && Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture) == Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture))
            || sql.Contains(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)!);

        var valueSql = log.Where(l => l.Sql.Contains(vt, StringComparison.OrdinalIgnoreCase)).ToList();
        var reads = valueSql.Where(l => Regex.IsMatch(l.Sql, @"^\s*(SELECT|WITH)\b", RegexOptions.IgnoreCase)).ToList();
        Assert.True(reads.Count > 0, "按差异保存应先读这条内容的旧值行，但值表上没有 SELECT（现在是整删整插）");
        Assert.All(reads, l =>
        {
            Assert.True(HasValue(l.Values, l.Sql, s.Own.Id), "读旧值行没有按内容 Id 限定：" + l.Sql);
            Assert.True(HasValue(l.Values, l.Sql, "ORG1"), "读旧值行没有带会话组织：" + l.Sql);
        });
        var writes = valueSql.Where(l => Regex.IsMatch(l.Sql, @"^\s*(DELETE|UPDATE)\b", RegexOptions.IgnoreCase)).ToList();
        Assert.All(writes, l => Assert.True(HasValue(l.Values, l.Sql, s.Own.Id) || Regex.IsMatch(l.Sql, @"\b" + Regex.Escape(I("Id")) + @"\s*(=|IN)", RegexOptions.IgnoreCase),
            "值表写命令既没限定内容 Id 也没按值行主键：" + l.Sql));
        // 模型索引表没有组织列，隔离靠主键：每条写命令都只针对这条内容
        var indexWrites = log.Where(l => l.Sql.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase)
            && Regex.IsMatch(l.Sql, @"\b(INSERT|UPDATE|DELETE)\b", RegexOptions.IgnoreCase)).ToList();
        Assert.NotEmpty(indexWrites);
        Assert.All(indexWrites, l => Assert.True(HasValue(l.Values, l.Sql, s.Own.Id), "索引表写命令没限定内容 Id：" + l.Sql));

        Assert.Equal(otherBefore, Snapshot(s.Other.Id));
        Assert.Equal(otherEntBefore, Snapshot(s.OtherEnterprise.Id));
        Assert.Equal(globalBefore, Snapshot(s.Global.Id));
        Assert.Contains("changed", TextIndex(s.Own.Id));
    }

    // ---------- I18 ----------
    [SkippableFact]
    public async Task I18_CurrentUserService_MissingOrg_IsNotUnrestricted()
    {
        var s = await SeedAsync();
        using var client = new SqlSugarClient(new List<SqlSugar.ConnectionConfig>
        {
            ConnectionConfigFactory.Create("DefaultConnection", ConnectionString, DbKind)
        });
        // 有用户、没有组织 claim
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("UserCode", "u1"), new Claim(ClaimTypes.Name, "u1") }, "test"));
        SqlSugarQueryFilters.ApplyForPrincipal(client, principal, ACLPlugins.Data.Services.LoadAllFilterExpressionSelector.Instance);
        List<string> orgs = new();
        var err = Record.Exception(() => orgs = client.Queryable<ContentItemRecord>().Select(r => r.OrgId).ToList());
        Assert.True(err != null || orgs.All(o => o == Star),
            $"缺组织的用户会话不受限，看到了：{string.Join(",", orgs.Distinct())}");

        // 系统会话（DataAuthContext.LoadAll）是唯一豁免：仍能看到全部
        using (DataAuthContext.LoadAll("系统会话（DataAuthContext.LoadAll）是唯一豁免：仍能看到全部"))
        {
            var all = await Session(User(null, null)).ListPageAsync(Type, new ContentListQuery { Take = 100 });
            Assert.Equal(4, all.Total);
        }
    }
}

public class ContentIsolationTests_Sqlite() : ContentIsolationCases(DbType.Sqlite);
public class ContentIsolationTests_SqlServer() : ContentIsolationCases(DbType.SqlServer);
public class ContentIsolationTests_MySql() : ContentIsolationCases(DbType.MySql);
public class ContentIsolationTests_Postgres() : ContentIsolationCases(DbType.PostgreSQL);
public class ContentIsolationTests_Oracle() : ContentIsolationCases(DbType.Oracle);

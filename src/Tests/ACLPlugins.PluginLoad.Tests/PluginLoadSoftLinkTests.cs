using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Xml.Linq;
using ACLPlugins.Abstractions.Reflection;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Data.Dialects;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Operations.Services;
using ACLPlugins.Runtime.Services;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.PluginLoad.Tests;

/// <summary>经插件加载后保存，规则在实体上。</summary>
[Collection("PluginCatalog")]
public class PluginLoadSoftLinkTests : IDisposable
{
    private const string EntityName = "ProbeBill";
    private readonly string _dbPath;
    private readonly ISqlSugarClient _db;
    private readonly IServiceProvider _sp;
    private readonly List<CollectibleAssemblyLoadContext> _contexts = new();

    public PluginLoadSoftLinkTests()
    {
        PageViewLocator.ClearCache();
        PageViewResolver.ClearCache();
        PluginAssemblyCatalog.ReplaceActiveContexts(Array.Empty<AssemblyLoadContext>());

        _dbPath = Path.Combine(Path.GetTempPath(), $"PluginSoftLink_{Guid.NewGuid():N}.sqlite");
        _db = new SqlSugarClient(ACLPlugins.Data.ConnectionConfigFactory.Create("DefaultConnection", AclTestDb.Conn($"Data Source={_dbPath};"), AclTestDb.Kind));
        _db.QueryFilter.AddTableFilter<ISoftDelete>(it => it.IsDeleted == false);
        DbFactory.Db = _db;
        EntityRuntime.IdGenerator = new SnowflakeIdGenerator(workerId: 0);

        var services = new ServiceCollection();
        services.AddSingleton<ISqlSugarClient>(_db);
        services.AddScoped<IDbContext, SqlSugarDbContext>();
        services.AddScoped(typeof(IRepository<>), typeof(SqlSugarRepository<>));
        services.AddScoped(typeof(IUnitOfWork<>), typeof(SqlSugarUnitOfWork<>));
        services.AddScoped<IUnitOfWorkManager, UnitOfWorkManager>();
        _sp = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        PageViewLocator.ClearCache();
        PageViewResolver.ClearCache();
        PluginAssemblyCatalog.ReplaceActiveContexts(Array.Empty<AssemblyLoadContext>());
        foreach (var context in _contexts)
        {
            try { context.Unload(); } catch { }
        }
        _db.Dispose();
        if (File.Exists(_dbPath))
        {
            try { AclTestDb.Release(_dbPath); } catch { }
                try { File.Delete(_dbPath); } catch { }
        }
    }

    [Fact]
    public async Task SoftLinkedEntity_LoadedWithPlugin_StillRunsOnSaving()
    {
        var root = FindRepoRoot();
        var owners = ProjectsThatCompile(root, "ProbeBill.cs");
        Assert.Equal(
            ["Tests/ACLPlugins.PluginLoad.Tests/ProbePlugin/ACLPlugins.PluginLoad.Probe.csproj"],
            owners);

        Assert.DoesNotContain(
            AssemblyLoadContext.Default.Assemblies,
            a => a.GetName().Name == "ACLPlugins.PluginLoad.Probe");

        var tfm = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Name;
        var dll = Path.Combine(root, "Tests", "ACLPlugins.PluginLoad.Tests", "ProbePlugin",
            "bin", "Debug", tfm, "ACLPlugins.PluginLoad.Probe.dll");
        Assert.True(File.Exists(dll), $"探针插件还没编出来：{dll}");

        var loaded = LoadPlugin(dll);
        MetadataBootstrapper.InitializeAssembly(loaded.Assembly);
        PluginAssemblyCatalog.ReplaceActiveContexts(new[] { loaded.LoadContext });
        PageViewLocator.ClearCache();
        PageViewResolver.ClearCache();

        var entityType = EntityRegistry.GetEntityType(EntityName);
        Assert.NotNull(entityType);
        Assert.Same(loaded.Assembly, entityType!.Assembly);
        Assert.Same(loaded.LoadContext, AssemblyLoadContext.GetLoadContext(entityType.Assembly));
        Assert.Equal(1, CountTypesNamed(EntityName, loaded.LoadContext));

        _db.CodeFirst.InitTables(entityType);

        var payload = JsonDocument.Parse("{\"Id\":0,\"Name\":\"row-1\",\"Stamp\":\"client\"}").RootElement.Clone();
        var saved = await new DataOperations(_sp).SaveAsync(EntityName, payload);

        Assert.Equal("on-saving", ReadStamp(saved));
        Assert.Equal("on-saving", ReadColumn("PROBE_SOFT_LINK_BILL", "row-1"));
    }

    /// <summary>同一份源文件进两个插件，后加载的类型仍会跑规则。</summary>
    [Fact]
    public async Task SameSource_LinkedByTwoPlugins_RulesRunWhicheverCopyWins()
    {
        var root = FindRepoRoot();
        Assert.Equal(2, ProjectsThatCompile(root, "DupBill.cs").Count);

        var first = LoadPlugin(ProbeDll(root, "ProbePlugin", "ACLPlugins.PluginLoad.Probe.dll"));
        MetadataBootstrapper.InitializeAssembly(first.Assembly);
        PluginAssemblyCatalog.ReplaceActiveContexts(new[] { first.LoadContext });
        PageViewLocator.ClearCache();
        PageViewResolver.ClearCache();

        var typeA = first.Assembly.GetTypes().Single(t => t.Name == "DupBill");
        _db.CodeFirst.InitTables(typeA);
        var gateway = new DataOperations(_sp);
        var savedA = await gateway.SaveAsync("DupBill", Payload("row-a"));
        Assert.IsType(typeA, savedA);
        Assert.Equal("rules", ReadStamp(savedA));

        var second = LoadPlugin(ProbeDll(root, "ProbePluginB", "ACLPlugins.PluginLoad.ProbeB.dll"));
        Assert.DoesNotContain(second.Assembly.GetTypes(), t => t.Name.EndsWith("PageView", StringComparison.Ordinal));
        MetadataBootstrapper.InitializeAssembly(second.Assembly);
        PluginAssemblyCatalog.ReplaceActiveContexts(new AssemblyLoadContext[] { first.LoadContext, second.LoadContext });
        PageViewLocator.ClearCache();
        PageViewResolver.ClearCache();

        var typeB = second.Assembly.GetTypes().Single(t => t.Name == "DupBill");
        Assert.NotSame(typeA, typeB);
        Assert.Same(typeB, EntityRegistry.GetEntityType("DupBill"));

        var resolver = new PageViewResolver();
        Assert.Same(typeB, resolver.ResolveEntityType("DupBill"));
        Assert.Same(typeB, resolver.ResolveEntityType("DupBill", " "));
        Assert.Same(typeA, resolver.ResolveEntityType("DupBill", "DupBill"));
        Assert.Throws<ACLPlugins.Abstractions.Routing.InvalidRequestException>(
            () => resolver.ResolveEntityType("DupBill", "ProbeBill"));

        // 现在按名字保存落到 B 那份 Type：B 没有 PageView，但规则在实体上，照样执行。
        var savedB = await gateway.SaveAsync("DupBill", Payload("row-b"));
        Assert.IsType(typeB, savedB);
        Assert.Equal("rules", ReadStamp(savedB));
        Assert.Equal("rules", ReadColumn("PROBE_DUP_BILL", "row-b"));

        // 规则拒绝也一样生效。
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => gateway.SaveAsync("DupBill", Payload("!bad")));
        Assert.Equal("名称不能以 ! 开头。", ex.Message);
        Assert.Equal(2, _db.Ado.GetInt($"select count(*) from {Physical("PROBE_DUP_BILL")}"));
    }

    private static JsonElement Payload(string name)
        => JsonDocument.Parse($"{{\"Id\":0,\"Name\":\"{name}\",\"Stamp\":\"client\"}}").RootElement.Clone();

    private PluginLoadResult LoadPlugin(string dll)
    {
        Assert.True(File.Exists(dll), $"探针插件还没编出来：{dll}");
        var loaded = new PluginAssemblyLoader().LoadFromPath(dll).Single();
        _contexts.Add(loaded.LoadContext);
        return loaded;
    }

    private static string ProbeDll(string root, string projectDir, string fileName)
    {
        var tfm = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Name;
        return Path.Combine(root, "Tests", "ACLPlugins.PluginLoad.Tests", projectDir, "bin", "Debug", tfm, fileName);
    }

    private static object? ReadStamp(object saved)
        => saved.GetType().GetProperty("Stamp")?.GetValue(saved);

    private string Physical(string name)
    {
        var dialect = SqlDialectFactory.Of(_db);
        return dialect.Quote(dialect.PhysicalName(name));
    }

    private string ReadColumn(string table, string name)
        => _db.Ado.GetString($"select {Physical("Stamp")} from {Physical(table)} where {Physical("Name")}='{name}'");

    private static int CountTypesNamed(string name, AssemblyLoadContext pluginContext)
    {
        var count = 0;
        var assemblies = AssemblyLoadContext.Default.Assemblies.Concat(pluginContext.Assemblies);
        foreach (var assembly in assemblies)
        {
            if (assembly.IsDynamic) continue;
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).Cast<Type>().ToArray(); }
            catch { continue; }
            count += types.Count(t => t.Name == name);
        }
        return count;
    }

    private static List<string> ProjectsThatCompile(string root, string fileName)
    {
        var owners = new List<string>();
        foreach (var csproj in Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories))
        {
            if (csproj.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || csproj.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                continue;

            XDocument doc;
            try { doc = XDocument.Load(csproj); }
            catch { continue; }

            var dir = Path.GetDirectoryName(csproj)!;
            var hits = doc.Descendants().Where(e => e.Name.LocalName == "Compile")
                .Select(e => (string?)e.Attribute("Include") ?? "")
                .Any(include => include.EndsWith(fileName, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(Path.GetFullPath(Path.Combine(dir, include.Replace('\\', Path.DirectorySeparatorChar)))));
            if (hits)
                owners.Add(Path.GetRelativePath(root, csproj).Replace('\\', '/'));
        }
        return owners;
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ACLPlugins.slnx")))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException("找不到仓库根目录。");
    }
}

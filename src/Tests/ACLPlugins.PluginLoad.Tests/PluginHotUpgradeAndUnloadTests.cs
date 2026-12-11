using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Abstractions.Reflection;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Operations.Services;
using ACLPlugins.Data.Validation;
using ACLPlugins.Runtime.Routing.Services;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Data.Sqlite;
using SqlSugar;

namespace ACLPlugins.PluginLoad.Tests;

[Collection("PluginCatalog")]
public class PluginHotUpgradeAndUnloadTests
{
    private sealed class EvictionTriggerDto
    {
        public string Ping { get; set; } = string.Empty;
    }

    private const string PluginSourceTemplate = @"
using ACLPlugins.Core.Framework;
using SqlSugar;

namespace ACLPlugins.HotUpgradeProbe {
    [SugarTable(""HOT_UPGRADE_PARENT"")]
    public class UpgradeParent : ManagedEntity {
        public static readonly Property<long> IdProperty = P<UpgradeParent>.Register(e => e.Id);
        [SugarColumn(IsPrimaryKey = true)]
        public long Id { get => GetProperty(IdProperty); set => SetProperty(IdProperty, value); }

        public static readonly Property<string> TitleProperty = P<UpgradeParent>.Register(e => e.Title);
        [SugarColumn(ColumnName = ""__COL_NAME__"")]
        public string Title { get => GetProperty(TitleProperty); set => SetProperty(TitleProperty, value); }
    }

    [SugarTable(""HOT_UPGRADE_CHILD"")]
    public class UpgradeChild : ManagedEntity {
        public static readonly Property<long> IdProperty = P<UpgradeChild>.Register(e => e.Id);
        [SugarColumn(IsPrimaryKey = true)]
        public long Id { get => GetProperty(IdProperty); set => SetProperty(IdProperty, value); }

        public static readonly RefIdProperty<long> ParentIdProperty = P<UpgradeChild>.RegisterRefId(e => e.ParentId);
        public long ParentId { get => GetProperty(ParentIdProperty); set => SetProperty(ParentIdProperty, value); }

        public static readonly RefEntityProperty<UpgradeParent> ParentProperty = P<UpgradeChild>.RegisterRef(e => e.Parent!, ParentIdProperty);
        [SugarColumn(IsIgnore = true)]
        public UpgradeParent? Parent { get => GetRefEntity(ParentProperty); set => SetRefEntity(ParentProperty, value); }

        public static readonly RefProperty<string> ParentTitleProperty = P<UpgradeChild>.RegisterRefProperty(e => e.ParentTitle, e => e.Parent!.Title);
        [SugarColumn(IsIgnore = true)]
        public string ParentTitle => GetProperty(ParentTitleProperty);
    }

    public class UpgradeApiDto {
        public string Keyword { get; set; } = string.Empty;
    }

    public class UpgradeService {
        public string Search(UpgradeApiDto dto) => dto.Keyword;
    }
}";

    private static byte[] CompilePlugin(string columnName)
    {
        _ = typeof(KeyAttribute).Assembly;
        _ = typeof(TableAttribute).Assembly;
        var source = PluginSourceTemplate.Replace("__COL_NAME__", columnName);

        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrWhiteSpace(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Cast<MetadataReference>();

        var compilation = CSharpCompilation.Create("ACLPlugins.HotUpgradeProbe")
            .WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddReferences(references)
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(source));

        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        if (!emit.Success)
            throw new InvalidOperationException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return ms.ToArray();
    }

    [Fact]
    public async Task BusinessPlugin_AfterCrudJsonRefAndHotColumnUpgrade_UsesNewColumnMapping_AndUnloadsOldAssembly()
    {
        var dllV1 = CompilePlugin("TITLE_V1");
        var dllV2 = CompilePlugin("TITLE_V2");
        var dbPath = Path.Combine(Path.GetTempPath(), $"hot_upgrade_{Guid.NewGuid():N}.sqlite");

        try
        {
            using (var setupDb = new SqlSugarClient(ConnectionConfigFactory.Create("HotUpgrade", $"DataSource={dbPath}", DbType.Sqlite)))
            {
                setupDb.Ado.ExecuteCommand(
                    "CREATE TABLE HOT_UPGRADE_PARENT (Id INTEGER PRIMARY KEY, TITLE_V1 TEXT, TITLE_V2 TEXT);" +
                    "INSERT INTO HOT_UPGRADE_PARENT (Id, TITLE_V1, TITLE_V2) VALUES (1, 'value-from-v1', 'value-from-v2');");
            }

            // 1. 加载 v1，执行查询、JSON 反序列化、导航属性读取与响应序列化
            var (weakV1, v1Title, v1RefTitle) = ExerciseV1AndSwitchOut(dbPath, dllV1);
            Assert.Equal("value-from-v1", v1Title);
            Assert.Equal("value-from-v1", v1RefTitle);

            // 2. 热升级到 v2，确认读取新列映射 TITLE_V2
            var (weakV2, v2Title) = ExerciseV2AndUnload(dbPath, dllV2);
            Assert.Equal("value-from-v2", v2Title);

            // 3. 等待 System.Text.Json 内部 1 秒缓存过期后触发 GC
            await Task.Delay(1150);
            _ = JsonSerializer.Deserialize<EvictionTriggerDto>(
                "{\"Ping\":\"ok\"}",
                new JsonSerializerOptions { TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() });

            for (var i = 0; i < 15 && (weakV1.IsAlive || weakV2.IsAlive); i++)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                if (weakV1.IsAlive || weakV2.IsAlive)
                    await Task.Delay(25);
            }

            Assert.False(weakV1.IsAlive, "v1 插件程序集在执行完数据库查询、JSON 反序列化与 [Ref] 读取后仍被宿主静态缓存钉住，未能卸载回收。");
            Assert.False(weakV2.IsAlive, "v2 插件程序集卸载后未能回收。");
        }
        finally
        {
            PluginAssemblyCatalog.ReplaceActiveContexts(Array.Empty<AssemblyLoadContext>());
            SqliteConnection.ClearAllPools();
            try { File.Delete(dbPath); } catch { }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference weakAlc, string? queriedTitle, string? refTitle) ExerciseV1AndSwitchOut(string dbPath, byte[] dllV1)
    {
        using var db = new SqlSugarClient(ConnectionConfigFactory.Create("HotUpgrade", $"DataSource={dbPath}", DbType.Sqlite));
        var alcV1 = new AssemblyLoadContext("hot-upgrade-v1", isCollectible: true);
        using var ms = new MemoryStream(dllV1);
        var asmV1 = alcV1.LoadFromStream(ms);

        PluginAssemblyCatalog.ReplaceActiveContexts([alcV1]);

        var parentType = asmV1.GetType("ACLPlugins.HotUpgradeProbe.UpgradeParent", throwOnError: true)!;
        var childType = asmV1.GetType("ACLPlugins.HotUpgradeProbe.UpgradeChild", throwOnError: true)!;
        var svcType = asmV1.GetType("ACLPlugins.HotUpgradeProbe.UpgradeService", throwOnError: true)!;

        // (a) SqlSugar 实体查询
        var queriedTitle = InvokeQueryTitle(db, parentType);

        // (b) DataOperations JSON 反序列化（使用按类型隔离的 JsonOptionsFor）
        var deserializedParent = JsonSerializer.Deserialize("{\"id\":\"1\",\"title\":\"json-v1\"}", parentType, DataOperations.JsonOptionsFor(parentType))!;

        // (c) FunctionAPI DefaultParameterBinder JSON 请求体绑定
        var binder = new DefaultParameterBinder(Microsoft.Extensions.Logging.Abstractions.NullLogger<DefaultParameterBinder>.Instance);
        var searchMethod = svcType.GetMethod("Search")!;
        var bindResult = binder.BindParametersAsync(
            new ACLPlugins.Abstractions.Routing.ApiFunctionInfo { ServiceType = svcType, MethodInfo = searchMethod },
            new Dictionary<string, object?>(),
            "{\"keyword\":\"hello\"}").GetAwaiter().GetResult();
        Assert.True(bindResult.Success);

        // (d) ManagedEntity [Ref] 导航路径读取
        var child = Activator.CreateInstance(childType)!;
        var queriedParentObj = InvokeQueryFirst(db, parentType);
        childType.GetProperty("Parent")!.SetValue(child, queriedParentObj);
        var refTitle = (string?)childType.GetProperty("ParentTitle")!.GetValue(child);

        // (e) HTTP 响应序列化（外层为宿主类型，内层列表包含插件实体）
        var shellJson = new AclJsonDefaults.ShellJsonOptions();
        var wrappedResponse = ACLPlugins.Abstractions.Routing.ApiResponse<List<object>>.Success(new List<object> { queriedParentObj });
        var serializedJson = JsonSerializer.Serialize(wrappedResponse, wrappedResponse.GetType(), shellJson.Options);
        Assert.Contains("value-from-v1", serializedJson);
        shellJson = null!;

        // (f) 切出活动集后，在途请求继续写缓存
        PluginAssemblyCatalog.ReplaceActiveContexts(Array.Empty<AssemblyLoadContext>());
        PageViewLocator.ClearCache();
        PageViewResolver.ClearCache();
        PageConfigRegistry.BeginGeneration();
        PageConfigRegistry.CompleteGeneration();

        _ = EntityRuleFactory.GetAttributeRuleSet(parentType);
        _ = deserializedParent;

        var weak = new WeakReference(alcV1);
        return (weak, queriedTitle, refTitle);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference weakAlc, string? queriedTitle) ExerciseV2AndUnload(string dbPath, byte[] dllV2)
    {
        using var db = new SqlSugarClient(ConnectionConfigFactory.Create("HotUpgrade", $"DataSource={dbPath}", DbType.Sqlite));
        var alcV2 = new AssemblyLoadContext("hot-upgrade-v2", isCollectible: true);
        using var ms = new MemoryStream(dllV2);
        var asmV2 = alcV2.LoadFromStream(ms);

        PluginAssemblyCatalog.ReplaceActiveContexts([alcV2]);

        var parentType = asmV2.GetType("ACLPlugins.HotUpgradeProbe.UpgradeParent", throwOnError: true)!;
        var queriedTitle = InvokeQueryTitle(db, parentType);

        PluginAssemblyCatalog.ReplaceActiveContexts(Array.Empty<AssemblyLoadContext>());
        var weak = new WeakReference(alcV2);
        return (weak, queriedTitle);
    }

    private static string? InvokeQueryTitle(ISqlSugarClient db, Type entityType)
    {
        var row = InvokeQueryFirst(db, entityType);
        return (string?)entityType.GetProperty("Title")!.GetValue(row);
    }

    private static object InvokeQueryFirst(ISqlSugarClient db, Type entityType)
    {
        var method = typeof(PluginHotUpgradeAndUnloadTests)
            .GetMethod(nameof(QueryFirstGeneric), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(entityType);
        return method.Invoke(null, [db])!;
    }

    private static T QueryFirstGeneric<T>(ISqlSugarClient db) where T : class, new()
        => db.Queryable<T>().First();
}

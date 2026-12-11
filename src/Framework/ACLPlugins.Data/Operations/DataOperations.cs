using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.DTOs;
using ACLPlugins.Data.Operations.Pipeline;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 托管实体按实体名查询、保存、导入、导出的唯一入口，负责解析实体类型并分派至对应执行器。
/// 保存流程统一按「范围 → 填充 → 校验 → 管道」执行，支持通过 <see cref="ISaveMiddleware"/> 扩展。
/// </summary>
public sealed class DataOperations
{
    private readonly OperationContext _ctx;
    private readonly DataQueryExecutor _query;
    private readonly DataSaveExecutor _save;
    private readonly ExcelImportExecutor _import;
    private readonly ExcelExportExecutor _export;

    public DataOperations(IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        _ctx = new OperationContext(serviceProvider);
        _query = new DataQueryExecutor(_ctx);
        _save = new DataSaveExecutor(_ctx);
        _import = new ExcelImportExecutor(_ctx, _save);
        _export = new ExcelExportExecutor(_ctx, _query);
    }

    private static readonly object CollectibleJsonGate = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Runtime.Loader.AssemblyLoadContext, WeakReference<JsonSerializerOptions>> CollectibleJsonOptions = CreateCollectibleJsonTable();

    private static System.Runtime.CompilerServices.ConditionalWeakTable<System.Runtime.Loader.AssemblyLoadContext, WeakReference<JsonSerializerOptions>> CreateCollectibleJsonTable()
    {
        var table = new System.Runtime.CompilerServices.ConditionalWeakTable<System.Runtime.Loader.AssemblyLoadContext, WeakReference<JsonSerializerOptions>>();
        ACLPlugins.Abstractions.Reflection.PluginTypeCaches.Register(new JsonCacheResettable(table));
        return table;
    }

    private sealed class JsonCacheResettable(System.Runtime.CompilerServices.ConditionalWeakTable<System.Runtime.Loader.AssemblyLoadContext, WeakReference<JsonSerializerOptions>> table)
        : ACLPlugins.Abstractions.Reflection.PluginTypeCaches.IResettable
    {
        public void Reset() => table.Clear();
    }

    /// <summary>统一的 JSON 序列化配置（兼容字符串数字、字符串枚举、宽松日期格式）。</summary>
    public static JsonSerializerOptions JsonOptions { get; } = CreateJsonOptions(freshResolver: false);

    /// <summary>插件实体用独立的 JSON 配置，随插件一起卸载。</summary>
    public static JsonSerializerOptions JsonOptionsFor(Type? type)
    {
        var collectibleType = ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.FindCollectibleType(type);
        if (collectibleType == null)
            return JsonOptions;

        var alc = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(collectibleType.Assembly);
        if (alc == null || !alc.IsCollectible)
            return JsonOptions;

        if (CollectibleJsonOptions.TryGetValue(alc, out var weak) && weak.TryGetTarget(out var cached))
            return cached;

        lock (CollectibleJsonGate)
        {
            if (CollectibleJsonOptions.TryGetValue(alc, out weak) && weak.TryGetTarget(out cached))
                return cached;

            var created = CreateJsonOptions(freshResolver: true);
            ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.AnchorToCollectibleType(collectibleType, created);
            CollectibleJsonOptions.AddOrUpdate(alc, new WeakReference<JsonSerializerOptions>(created));
            return created;
        }
    }

    private static JsonSerializerOptions CreateJsonOptions(bool freshResolver)
    {
        var options = freshResolver
            ? ACLPlugins.Abstractions.Json.AclJsonDefaults.CreateFreshOptions()
            : ACLPlugins.Abstractions.Json.AclJsonDefaults.CreateExtended();
        // 全局选项里的 JsonStringEnumConverter 会先接住枚举，null / "" 直接抛异常。
        // 保存走这里，未选的下拉要落到默认值，所以换成 FlexibleEnumConverter。
        for (var i = options.Converters.Count - 1; i >= 0; i--)
        {
            if (options.Converters[i] is JsonStringEnumConverter)
                options.Converters.RemoveAt(i);
        }

        options.Converters.Add(new ACLPlugins.Data.Services.FlexibleStringConverter());
        options.Converters.Add(new ACLPlugins.Data.Services.FlexibleEnumConverterFactory());
        options.Converters.Add(new ACLPlugins.Data.Services.FlexibleDateTimeConverter());
        options.Converters.Add(new ACLPlugins.Data.Services.FlexibleNullableDateTimeConverter());
        return options;
    }

    private Type EntityType(string entityName, string? viewCode = null) => _ctx.Pages.ResolveEntityType(entityName, viewCode);

    private IEntityDispatch For(string entityName, string? viewCode = null) => EntityDispatch.For(EntityType(entityName, viewCode));

    /// <summary>会写库的入口：目录托管的实体（模块、页面、按钮目录）不允许经数据操作改。</summary>
    private IEntityDispatch ForWrite(string entityName, string? viewCode = null)
    {
        var type = EntityType(entityName, viewCode);
        CatalogManagedAttribute.ThrowIfManaged(type);
        return EntityDispatch.For(type);
    }

    // ==========================================
    // 查询
    // ==========================================

    /// <summary>分页查询：filter DSL、多字段排序、关键字、分页。</summary>
    /// <param name="skipEagerLoad">不自动带出的视图 EagerLoad 属性（调用方没有这些关联的查看权限），返回前置空。</param>
    /// <param name="deniedChildEntities">当前用户无权查看的子表实体名；结果里所有层级这些类型的子列表置为空集合。</param>
    public Task<PagedResult<object>> GetAllPagedAsync(
        string entityName,
        string? filter = null,
        string? orderBy = null,
        int pageIndex = 1,
        int pageSize = 20,
        List<string>? includes = null,
        string? keyword = null,
        List<string>? searchFields = null,
        string? viewCode = null,
        IEnumerable<string>? skipEagerLoad = null,
        IEnumerable<string>? deniedChildEntities = null)
        => For(entityName, viewCode).PageAsync(_query, new DataQuery
        {
            ViewCode = viewCode,
            Filter = filter,
            OrderBy = orderBy,
            Keyword = keyword,
            SearchFields = searchFields,
            Includes = includes,
            Page = DataQueryExecutor.ClampPage(pageIndex, pageSize),
            SkipEagerLoad = DataQuery.NameSet(skipEagerLoad),
            DeniedChildEntities = DataQuery.NameSet(deniedChildEntities)
        });

    /// <summary>读父记录上一个集合选择字段的完整子行（经父页面的查询钩子和行范围）。</summary>
    public Task<SelectionFieldSnapshot> ReadSelectionAsync(string entity, string id, string field, string? viewCode = null)
    {
        viewCode ??= entity;
        return For(entity, viewCode).ReadSelectionAsync(_query, id, field, viewCode);
    }

    // ==========================================
    // 端点鉴权用的元数据
    // ==========================================

    /// <summary>从根实体出发，经子列表属性（任意层级）能带出的所有子表实体名，供端点逐个鉴权。</summary>
    public IReadOnlyCollection<string> GetReachableChildEntityNames(string entityName)
    {
        var rootType = EntityType(entityName);
        var seen = new HashSet<Type> { rootType };
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<Type>();
        stack.Push(rootType);
        while (stack.Count > 0)
        {
            foreach (var lp in ManagedPropertyRepository.Instance.GetProperties(stack.Pop()).OfType<IListProperty>())
            {
                names.Add(lp.ListEntityType.Name);
                if (seen.Add(lp.ListEntityType)) stack.Push(lp.ListEntityType);
            }
        }
        return names;
    }

    /// <summary>
    /// 一次查询会连带加载的关联实体名：客户端 includes 加视图 Eager 路径，嵌套路径（A.B）逐级展开。供端点在取数前逐个鉴权。
    /// </summary>
    public IReadOnlyCollection<string> GetIncludedEntityNames(string entityName, IEnumerable<string>? includes, string? viewCode = null, bool includeViewEagerLoad = true)
    {
        var rootType = EntityType(entityName, viewCode);
        var paths = new List<string>(includes ?? Enumerable.Empty<string>());
        if (includeViewEagerLoad) paths.AddRange(GetViewEagerLoadProperties(entityName, viewCode));

        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            var current = rootType;
            foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var prop = current.GetProperty(segment, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                if (prop == null) break;
                var t = prop.PropertyType;
                var element = t.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(t)
                    ? t.GetGenericArguments()[0]
                    : t;
                if (!typeof(ManagedEntity).IsAssignableFrom(element)) break;
                result.Add(element.Name);
                current = element;
            }
        }
        return result;
    }

    /// <summary>视图显式 EagerLoadProperties。</summary>
    public IReadOnlyList<string> GetViewEagerLoadProperties(string entityName, string? viewCode = null)
        => For(entityName, viewCode).ViewEagerLoadProperties(_ctx, viewCode);

    // ==========================================
    // 保存
    // ==========================================

    /// <summary>页面单条保存：主表加提交的子列表（全量，没提交的子行删除）。返回保存后的实体。</summary>
    public Task<object> SaveAsync(string entityName, JsonElement payload, DataAction? forcedAction = null, string? viewCode = null)
        => ForWrite(entityName, viewCode).SaveAsync(_save, payload, forcedAction, viewCode);

    /// <summary>这次单条保存实际执行的动作，端点据此鉴权。payload 解析不了时按新增（保存同样会失败）。</summary>
    public DataAction ResolveSaveAction(string entityName, JsonElement payload, DataAction? requested = null, string? viewCode = null)
    {
        if (payload.ValueKind != JsonValueKind.Object) return requested ?? DataAction.Insert;
        object? entity;
        try
        {
            using (ManagedEntity.SuspendValidation())
            {
                var targetType = EntityType(entityName, viewCode);
                entity = JsonSerializer.Deserialize(payload.GetRawText(), targetType, JsonOptionsFor(targetType));
            }
        }
        catch (JsonException)
        {
            return requested ?? DataAction.Insert;
        }
        return entity == null ? requested ?? DataAction.Insert : DataSaveExecutor.ResolveAction(entity, requested);
    }

    /// <summary>
    /// 服务端保存一张聚合：主表和已加载的子列表一起写，规则与页面保存相同（范围、填充、校验、实体规则、插件中间件）。
    /// 子表只增改、不删：服务端手里的聚合常常只放了新行。要删子行就显式删（<c>IRepository&lt;TChild&gt;.DeleteAsync</c>）。
    /// 外层已有工作单元时加入外层事务。
    /// </summary>
    public Task<T> SaveAsync<T>(T aggregate, string? viewCode = null) where T : ManagedEntity, new()
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        return _save.SaveAsync(aggregate, viewCode);
    }

    /// <summary>批量保存每一行实际执行的动作（去重），与 <see cref="BatchSavePayloadAsync"/> 同一次解析规则，端点和命令据此鉴权。</summary>
    public IReadOnlyList<DataAction> ResolveBatchSaveActions(string entityName, JsonElement payload, string? viewCode = null)
        => For(entityName, viewCode).BatchActions(_save, payload);

    /// <summary>页面批量保存：<c>{ Inserts, Updates, Deletes }</c> 一个事务提交。</summary>
    public async Task<bool> BatchSavePayloadAsync(string entityName, JsonElement payload, string? viewCode = null)
    {
        await ForWrite(entityName, viewCode).SaveBatchAsync(_save, payload, viewCode);
        return true;
    }

    /// <param name="batchSaveDto">实体类型必须是 <c>BatchSaveDto&lt;实体&gt;</c>。</param>
    public async Task<bool> BatchSaveAsync(string entityName, object batchSaveDto, string? viewCode = null)
    {
        await ForWrite(entityName, viewCode).SaveBatchAsync(_save, batchSaveDto, viewCode);
        return true;
    }

    // ==========================================
    // 导出
    // ==========================================

    /// <summary>按导出方式取数后生成 Excel。返回的流是临时文件（关闭即删除），调用方必须释放。</summary>
    public Task<Stream> ExportToExcelAsync(string entityName, ExportRequestDto request, string? viewCode = null, IEnumerable<string>? skipEagerLoad = null,
        IEnumerable<string>? deniedChildEntities = null, CancellationToken cancellationToken = default)
        => For(entityName, viewCode).ExportAsync(_export, request, new DataQuery
        {
            ViewCode = viewCode,
            SkipEagerLoad = DataQuery.NameSet(skipEagerLoad),
            DeniedChildEntities = DataQuery.NameSet(deniedChildEntities)
        }, cancellationToken);

    // ==========================================
    // 导入
    // ==========================================

    /// <summary>导入空白模板（字段列头与必填星号标注）；页面指定了模板文件时用那个文件。</summary>
    public Task<Stream> GenerateImportTemplateAsync(string entityName, string? viewCode = null)
        => For(entityName, viewCode).ImportTemplateAsync(_import, viewCode);

    /// <summary>导入预校验：解析并校验所有行，返回每行结果，不写库。</summary>
    public Task<ImportPreviewDto> PreviewImportFromExcelAsync(string entityName, Stream stream, string? viewCode = null)
        => For(entityName, viewCode).PreviewImportAsync(_import, stream, viewCode);

    /// <param name="validRowIndexes">预校验通过的行号（Excel 实际行号，从 2 起）；传入时仅导入这些行，其余行跳过。</param>
    public Task<ImportResultDto> ImportFromExcelAsync(string entityName, Stream stream, IReadOnlySet<int>? validRowIndexes = null, string? viewCode = null)
        => ForWrite(entityName, viewCode).ImportAsync(_import, stream, validRowIndexes, viewCode);

    /// <summary>导入失败的行（带行号与原因）导出为 Excel，供用户修正后重导。</summary>
    public Task<Stream> ExportFailedRowsAsync(List<ImportFailedRowDto> failedRows)
        => ExcelExporter.WriteFailedRowsAsync(failedRows);
}

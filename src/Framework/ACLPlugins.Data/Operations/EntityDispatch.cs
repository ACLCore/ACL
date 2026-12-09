using System.Collections;
using System.Text.Json;
using ACLPlugins.Abstractions.Reflection;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.DTOs;
using ACLPlugins.Data.Operations.Services;
using ACLPlugins.Data.Services;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 按实体名进来的调用只在运行时知道实体类型；这里把它接到执行器的泛型方法上。
/// 每个实体类型建一次 <see cref="EntityDispatch{T}"/>，之后都是普通的接口调用。所有按类型分派的入口都列在这一个接口上。
/// </summary>
internal interface IEntityDispatch
{
    Task<PagedResult<object>> PageAsync(DataQueryExecutor reader, DataQuery query);
    Task<SelectionFieldSnapshot> ReadSelectionAsync(DataQueryExecutor reader, string id, string field, string? viewCode);
    IReadOnlyList<string> ViewEagerLoadProperties(OperationContext ctx, string? viewCode);

    Task<object> SaveAsync(DataSaveExecutor save, JsonElement payload, DataAction? action, string? viewCode);
    Task SaveBatchAsync(DataSaveExecutor save, JsonElement changes, string? viewCode);
    IReadOnlyList<DataAction> BatchActions(DataSaveExecutor save, JsonElement changes);
    Task SaveBatchAsync(DataSaveExecutor save, object changes, string? viewCode);
    Task WriteChildListAsync(DataSaveExecutor save, object parentId, IList items, bool copy, ChildSync sync);
    Task<bool> IsVisibleAsync(OperationContext ctx, object id);

    Task<Stream> ExportAsync(ExcelExportExecutor export, ExportRequestDto request, DataQuery scope, CancellationToken cancellationToken);
    Task<Stream> ImportTemplateAsync(ExcelImportExecutor import, string? viewCode);
    Task<ImportPreviewDto> PreviewImportAsync(ExcelImportExecutor import, Stream file, string? viewCode);
    Task<ImportResultDto> ImportAsync(ExcelImportExecutor import, Stream file, IReadOnlySet<int>? rows, string? viewCode);
}

internal static class EntityDispatch
{
    private static readonly PluginTypeCache<Type, IEntityDispatch> Cache = new();

    public static IEntityDispatch For(Type entityType)
        => Cache.GetOrAdd(entityType, static type => (IEntityDispatch)Activator.CreateInstance(typeof(EntityDispatch<>).MakeGenericType(type))!);
}

internal sealed class EntityDispatch<T> : IEntityDispatch where T : ManagedEntity, new()
{
    public Task<PagedResult<object>> PageAsync(DataQueryExecutor reader, DataQuery query) => reader.PageAsync<T>(query);

    public Task<SelectionFieldSnapshot> ReadSelectionAsync(DataQueryExecutor reader, string id, string field, string? viewCode)
        => reader.ReadSelectionAsync<T>(id, field, viewCode);

    public IReadOnlyList<string> ViewEagerLoadProperties(OperationContext ctx, string? viewCode)
        => ctx.Pages.Resolve<T>(ctx.Services, viewCode)?.ViewMeta?.EagerLoadProperties?.ToList() ?? new List<string>();

    public Task<object> SaveAsync(DataSaveExecutor save, JsonElement payload, DataAction? action, string? viewCode)
        => save.SaveAsync<T>(payload, action, viewCode);

    public Task SaveBatchAsync(DataSaveExecutor save, JsonElement changes, string? viewCode) => save.SaveBatchAsync<T>(changes, viewCode);

    public IReadOnlyList<DataAction> BatchActions(DataSaveExecutor save, JsonElement changes) => save.BatchActions<T>(changes);

    public Task SaveBatchAsync(DataSaveExecutor save, object changes, string? viewCode)
        => changes is BatchSaveDto<T> dto
            ? save.SaveBatchAsync(dto, viewCode)
            : throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("批量保存实体类型与视图不匹配。");

    public Task WriteChildListAsync(DataSaveExecutor save, object parentId, IList items, bool copy, ChildSync sync)
        => save.WriteChildListAsync<T>(parentId, items, copy, sync);

    public Task<bool> IsVisibleAsync(OperationContext ctx, object id) => DataQueryExecutor.IsVisibleAsync<T>(ctx, id);

    public Task<Stream> ExportAsync(ExcelExportExecutor export, ExportRequestDto request, DataQuery scope, CancellationToken cancellationToken)
        => export.ExportAsync<T>(request, scope, cancellationToken);

    public Task<Stream> ImportTemplateAsync(ExcelImportExecutor import, string? viewCode) => import.TemplateAsync<T>(viewCode);

    public Task<ImportPreviewDto> PreviewImportAsync(ExcelImportExecutor import, Stream file, string? viewCode)
        => import.PreviewAsync<T>(file, viewCode);

    public Task<ImportResultDto> ImportAsync(ExcelImportExecutor import, Stream file, IReadOnlySet<int>? rows, string? viewCode)
        => import.ImportAsync<T>(file, rows, viewCode);
}

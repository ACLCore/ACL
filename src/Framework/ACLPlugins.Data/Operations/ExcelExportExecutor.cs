using ACLPlugins.Abstractions.Time;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.DTOs;
using ACLPlugins.Data.Security;

namespace ACLPlugins.Data.Operations;

/// <summary>导出：按导出方式选读取路径，取数只经 <see cref="DataQueryExecutor"/>，列、格式化、写流交给 <see cref="ExcelExporter"/>。</summary>
internal sealed class ExcelExportExecutor(OperationContext ctx, DataQueryExecutor reader)
{
    /// <param name="scope">视图和按权限裁剪的条件（ViewCode、SkipEagerLoad、DeniedChildEntities）。</param>
    public async Task<Stream> ExportAsync<T>(ExportRequestDto request, DataQuery scope, CancellationToken cancellationToken) where T : ManagedEntity, new()
    {
        using var operationScope = OrganizationDataOperation.Enter(typeof(T), "Export");
        // 与列表一致：按页面当前视图取数（列、OnQuerying 过滤都跟视图走），不能退回默认视图。
        var setting = ctx.Pages.Resolve<T>(ctx.Services, scope.ViewCode);
        var formatter = ctx.Services.GetService(typeof(ISiteTimeFormatter)) as ISiteTimeFormatter;
        var timeOptions = formatter != null ? await formatter.GetOptionsAsync() : SiteTimeOptions.Default;
        var query = scope with { Filter = request.Filter, Includes = request.Includes, OrderBy = request.OrderBy };
        if (request.ExportMode == ExportMode.CurrentPage)
        {
            var (rows, _) = await reader.ReadAsync<T>(query with { Page = DataQueryExecutor.ClampPage(request.PageIndex, request.PageSize) });
            return await ExcelExporter.WriteEntitiesAsync(setting, rows, formatter, timeOptions, cancellationToken);
        }
        // 没勾选就导出空表，不能放大成全部
        if (request.ExportMode == ExportMode.Selected)
            query = query with { Ids = request.SelectedIds ?? new List<object>() };
        return await ExcelExporter.WriteEntitiesAsync(setting, reader.ReadBatchesAsync<T>(query, cancellationToken), formatter, timeOptions, cancellationToken);
    }
}

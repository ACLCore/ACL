using System.Reflection;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Abstractions.Time;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.DTOs;
using ACLPlugins.UI.Definition.ClientMetaModel;
using MiniExcelLibs;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 通用 Excel 导出：列解析、单元格格式化、写流（取数由 DataOperations 负责）。
/// </summary>
internal static class ExcelExporter
{
    internal static Task<Stream> WriteEntitiesAsync<T>(PageView<T>? setting, IReadOnlyList<T> entities,
        ISiteTimeFormatter? timeFormatter = null, SiteTimeOptions? timeOptions = null,
        CancellationToken cancellationToken = default) where T : ManagedEntity
        => SaveAsStreamAsync(entities.Select(RowBuilder(setting, timeFormatter, timeOptions)), cancellationToken);

    /// <summary>边读边写：每来一批实体就写进文件，内存里只留当前这一批。</summary>
    internal static Task<Stream> WriteEntitiesAsync<T>(PageView<T>? setting, IAsyncEnumerable<List<T>> batches,
        ISiteTimeFormatter? timeFormatter = null, SiteTimeOptions? timeOptions = null,
        CancellationToken cancellationToken = default) where T : ManagedEntity
        => SaveAsStreamAsync(Rows(batches, RowBuilder(setting, timeFormatter, timeOptions), cancellationToken), cancellationToken);

    private static async IAsyncEnumerable<Dictionary<string, object?>> Rows<T>(IAsyncEnumerable<List<T>> batches,
        Func<T, Dictionary<string, object?>> build,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var batch in batches.WithCancellation(cancellationToken))
            foreach (var entity in batch)
                yield return build(entity);
    }

    private static Func<T, Dictionary<string, object?>> RowBuilder<T>(PageView<T>? setting,
        ISiteTimeFormatter? timeFormatter, SiteTimeOptions? timeOptions) where T : ManagedEntity
    {
        var columns = ExportColumnResolver.Resolve(setting?.ViewMeta, typeof(T));
        // 标了密文序列化的字段（PasswordHash、SecurityStamp 等）接口里不下发，导出同样不能带出
        var propInfoMap = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => !IsSecret(p))
            .ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);
        return entity => BuildRow(entity, columns, propInfoMap, timeFormatter, timeOptions);
    }

    internal static async Task<Stream> WriteFailedRowsAsync(IReadOnlyList<ImportFailedRowDto> failedRows)
    {
        var rowIndexHeader = ACLPlugins.Abstractions.Localization.UiText.T("失败行号");
        var reasonHeader = ACLPlugins.Abstractions.Localization.UiText.T("失败原因");
        var excelRows = new List<Dictionary<string, object?>>(failedRows.Count);
        foreach (var fail in failedRows)
        {
            var row = new Dictionary<string, object?>
            {
                [rowIndexHeader] = fail.RowIndex,
                [reasonHeader] = fail.Reason
            };

            if (fail.RowData != null)
            {
                foreach (var kvp in fail.RowData)
                    row[kvp.Key] = kvp.Value;
            }

            excelRows.Add(row);
        }

        return await SaveAsStreamAsync(excelRows);
    }

    /// <summary>
    /// 不允许出现在导出文件里的字段：标了 <see cref="ACLPlugins.Abstractions.Json.SecretStringJsonConverter"/> 的属性。
    /// </summary>
    internal static bool IsSecret(PropertyInfo p)
    {
        var converter = p.GetCustomAttribute<System.Text.Json.Serialization.JsonConverterAttribute>(true);
        return converter?.ConverterType == typeof(ACLPlugins.Abstractions.Json.SecretStringJsonConverter);
    }

    private static Dictionary<string, object?> BuildRow<T>(
        T entity,
        IReadOnlyList<EntityPropertyMeta> columns,
        Dictionary<string, PropertyInfo> propInfoMap,
        ISiteTimeFormatter? timeFormatter,
        SiteTimeOptions? timeOptions)
    {
        var row = new Dictionary<string, object?>();

        if (columns.Count == 0)
        {
            foreach (var kvp in propInfoMap)
                row[kvp.Key] = FormatCellValue(null, kvp.Value.GetValue(entity), timeFormatter, timeOptions);
            return row;
        }

        foreach (var pMeta in columns)
        {
            var propName = !string.IsNullOrEmpty(pMeta.Selection?.DisplayField)
                ? pMeta.Selection.DisplayField
                : pMeta.PropertyName;
            if (string.IsNullOrEmpty(propName)) continue;
            if (!propInfoMap.TryGetValue(propName, out var pInfo)) continue;

            var colName = pMeta.Label ?? pMeta.PropertyName ?? propName;
            row[colName] = FormatCellValue(pMeta, pInfo.GetValue(entity), timeFormatter, timeOptions);
        }

        return row;
    }

    internal static object? FormatCellValue(EntityPropertyMeta? meta, object? rawVal,
        ISiteTimeFormatter? timeFormatter = null, SiteTimeOptions? timeOptions = null)
    {
        if (rawVal == null) return string.Empty;

        if (rawVal is bool bVal)
            return bVal
                ? ACLPlugins.Abstractions.Localization.UiText.T("是")
                : ACLPlugins.Abstractions.Localization.UiText.T("否");

        if (rawVal is DateTime dtVal)
        {
            if (timeFormatter != null && timeOptions != null)
                return timeFormatter.Format(dtVal, timeOptions, meta?.EditorType, meta?.Format, string.Empty);
            return dtVal.ToString(SiteTimeFormats.Default);
        }

        if (meta?.EnumOptions?.Count > 0)
        {
            var strVal = rawVal.ToString();
            var option = meta.EnumOptions.FirstOrDefault(o =>
                o.RawValue?.ToString() == strVal || o.Value.ToString() == strVal || o.Key == strVal || o.Label == strVal);
            if (option != null) return option.Label;
        }

        if (rawVal is Enum enumVal)
            return enumVal.GetDisplayName();

        return rawVal;
    }

    /// <summary>写到临时文件而不是 MemoryStream：大导出不占进程内存。流关闭时文件自动删除，调用方必须释放。</summary>
    private static async Task<Stream> SaveAsStreamAsync(object rows, CancellationToken cancellationToken = default)
    {
        var stream = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None,
            81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            await MiniExcel.SaveAsAsync(stream, rows, cancellationToken: cancellationToken);
            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }
}

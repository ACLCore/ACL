using System.Linq.Expressions;
using System.Reflection;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.DTOs;
using ACLPlugins.Data.Operations.Utils;
using ACLPlugins.Data.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiniExcelLibs;
using SqlSugar;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 导入：解析 → 装匹配、预取排重、逐行校验 → 同一记录多行只留最后一行 → 分块写入（每行经 <see cref="DataSaveExecutor.ApplyAsync{T}(T, string?)"/>）。
/// 预校验只走前两步，不写库。
/// </summary>
internal sealed class ExcelImportExecutor(OperationContext ctx, DataSaveExecutor save)
{
    private const int ChunkSize = 1000;
    private const string Component = "DataOperations";

    private readonly IClientErrorMapper? _errorMapper = ctx.Services.GetService<IClientErrorMapper>();
    private readonly ILogger _logger = ctx.Services.GetService<ILoggerFactory>()?.CreateLogger(Component) ?? NullLogger.Instance;

    /// <summary>Excel 里的一行：原始单元格、归一后的行数据（失败明细和预览用）、解析出的实体、失败原因。</summary>
    private sealed class SheetRow<T> where T : ManagedEntity
    {
        public required int Index { get; init; }
        public required IDictionary<string, object?> Source { get; init; }
        public required Dictionary<string, object?> Data { get; init; }
        public T? Entity { get; init; }
        public ClientReason? Error { get; set; }
    }

    // ==========================================
    // 模板
    // ==========================================

    public async Task<Stream> TemplateAsync<T>(string? viewCode) where T : ManagedEntity, new()
    {
        var setting = ctx.Pages.Resolve<T>(ctx.Services, viewCode);
        var templateFile = OpenImportTemplate(setting);
        if (templateFile != null) return templateFile;

        var headerRow = new Dictionary<string, object?>();
        foreach (var header in ExcelImporter.GetColumnHeaders(ExcelImporter.CreateSheetContext(setting)))
            headerRow[header] = string.Empty;

        var stream = new MemoryStream();
        await MiniExcel.SaveAsAsync(stream, new List<Dictionary<string, object?>> { headerRow });
        stream.Position = 0;
        return stream;
    }

    /// <summary>页面指定了模板文件时，优先读 wwwroot/Templates/{界面语言}/ 下的同名文件，没有再读 wwwroot/Templates/ 下的。</summary>
    private MemoryStream? OpenImportTemplate<T>(PageView<T>? setting) where T : ManagedEntity
    {
        var fileName = setting?.ViewMeta.ImportTemplateFile;
        if (string.IsNullOrWhiteSpace(fileName)) return null;

        var dir = Path.Combine(PluginDirectoryOf(setting!.GetType().Assembly) ?? "", "wwwroot", "Templates");
        var localized = Path.Combine(dir, System.Globalization.CultureInfo.CurrentUICulture.Name, fileName);
        var path = File.Exists(localized) ? localized : Path.Combine(dir, fileName);
        if (!File.Exists(path))
            throw new InvalidRequestException("导入模板文件不存在：{0}", fileName);
        return new MemoryStream(File.ReadAllBytes(path));
    }

    private string? PluginDirectoryOf(Assembly assembly)
    {
        if (!string.IsNullOrWhiteSpace(assembly.Location))
            return Path.GetDirectoryName(assembly.Location);

        foreach (var startup in ctx.Services.GetServices<ACLPlugins.Abstractions.IModuleStartup>())
        {
            if (startup is ACLPlugins.Core.ModuleStartup module
                && module.GetType().Assembly == assembly
                && !string.IsNullOrWhiteSpace(module.PluginDirectory))
                return module.PluginDirectory;
        }

        return null;
    }

    // ==========================================
    // 预校验与导入
    // ==========================================

    /// <summary>解析并校验所有行，返回每行的结果，不写库。</summary>
    public async Task<ImportPreviewDto> PreviewAsync<T>(Stream file, string? viewCode) where T : ManagedEntity, new()
    {
        using var lazyScope = EntityRuntime.UseLazyLoader(ctx.LazyLoader);
        var setting = ctx.Pages.Resolve<T>(ctx.Services, viewCode);
        var sheet = ExcelImporter.CreateSheetContext(setting);
        var preview = new ImportPreviewDto { Headers = ExcelImporter.GetColumnHeaders(sheet).ToList() };

        var source = await ReadSheetAsync(file);
        if (source.Count == 0) return preview;
        preview.TotalCount = source.Count;

        var rows = Parse(sheet, source, include: null);
        using (Validate(setting, rows)) { }

        foreach (var row in rows)
        {
            var valid = row.Error == null;
            if (valid)
            {
                preview.ValidCount++;
                preview.ValidRowIndexes.Add(row.Index);
            }
            else
            {
                preview.InvalidCount++;
            }
            preview.Rows.Add(new ImportPreviewRowDto { RowIndex = row.Index, IsValid = valid, ErrorReason = row.Error?.Message, RowData = row.Data });
        }
        return preview;
    }

    /// <param name="validRowIndexes">预校验通过的行号（Excel 实际行号，从 2 起）；传入时仅导入这些行，其余行跳过。</param>
    public async Task<ImportResultDto> ImportAsync<T>(Stream file, IReadOnlySet<int>? validRowIndexes, string? viewCode) where T : ManagedEntity, new()
    {
        using var lazyScope = EntityRuntime.UseLazyLoader(ctx.LazyLoader);
        var result = new ImportResultDto();
        var setting = ctx.Pages.Resolve<T>(ctx.Services, viewCode);
        var sheet = ExcelImporter.CreateSheetContext(setting);

        var source = await ReadSheetAsync(file);
        if (source.Count == 0)
        {
            result.Message = UiText.T("上传的 Excel 文件中没有数据行。");
            return result;
        }

        var rows = Parse(sheet, source, validRowIndexes);
        var skippedCount = source.Count - rows.Count;
        // 排重预取只包预校验；写库时 ApplyAsync 再走单条查库，子行等未预取的规则不会被短路
        using (Validate(setting, rows))
        {
            foreach (var row in rows.Where(r => r.Error != null))
                Fail(result, row, row.Error!);
        }

        var (writes, covered) = KeepLastRowPerRecord(setting, rows.Where(r => r.Error == null).ToList());
        await WriteAsync(sheet, writes, result, viewCode);
        ReportCoveredRows(result, covered);

        result.Message = validRowIndexes != null
            ? UiText.T("导入成功数据【{0}】条，失败数据【{1}】条，已跳过【{2}】条预校验无效行。", result.SuccessCount, result.FailedCount, skippedCount)
            : UiText.T("导入成功数据【{0}】条，失败数据【{1}】条。", result.SuccessCount, result.FailedCount);
        return result;
    }

    private static async Task<List<IDictionary<string, object?>>> ReadSheetAsync(Stream file)
        => (await file.QueryAsync(useHeaderRow: true)).Cast<IDictionary<string, object?>>().ToList();

    /// <summary>逐行解析成实体；解析失败的行带上原因。行号是 Excel 实际行号（表头是第 1 行）。</summary>
    private List<SheetRow<T>> Parse<T>(ExcelImporter.SheetContext<T> sheet, List<IDictionary<string, object?>> source, IReadOnlySet<int>? include)
        where T : ManagedEntity, new()
    {
        var duplicateTracker = ExcelImporter.CreateBatchDuplicateTracker(sheet);
        var rows = new List<SheetRow<T>>(source.Count);
        for (var i = 0; i < source.Count; i++)
        {
            var index = i + 2;
            if (include != null && !include.Contains(index)) continue;
            var data = ExcelImporter.NormalizeRowData(sheet, source[i]);
            try
            {
                var entity = new T();
                ExcelImporter.ParseRow(sheet, entity, source[i], duplicateTracker);
                rows.Add(new SheetRow<T> { Index = index, Source = source[i], Data = data, Entity = entity });
            }
            catch (Exception ex)
            {
                rows.Add(new SheetRow<T> { Index = index, Source = source[i], Data = data, Error = RowFailureReason(index, ex) });
            }
        }
        return rows;
    }

    /// <summary>
    /// 装上匹配到的已有记录、预取排重，再逐行校验。返回的排重预取只应包住本次预校验，写库前必须释放。
    /// </summary>
    private IDisposable? Validate<T>(PageView<T>? setting, List<SheetRow<T>> rows) where T : ManagedEntity, new()
    {
        var entities = rows.Where(r => r.Entity != null).Select(r => r.Entity!).ToList();
        AttachImportMatches(setting, entities);
        var probe = BeginDuplicateProbe(setting, entities);
        foreach (var row in rows)
            if (row.Error == null) row.Error = ctx.Pages.ValidateToError(setting, row.Entity!);
        return probe;
    }

    /// <summary>
    /// 页面声明了匹配列时，同一条记录在文件里出现多行，只写最后一行；前面的行算被覆盖，结果跟着最后一行。
    /// 与文件内去重使用相同规则：去首尾空格、不区分大小写。
    /// </summary>
    private static (List<SheetRow<T>> Writes, List<(SheetRow<T> Row, int By)> Covered) KeepLastRowPerRecord<T>(
        PageView<T>? setting, List<SheetRow<T>> rows) where T : ManagedEntity
    {
        var matchColumns = setting?.ViewMeta.ImportMatchProperties;
        if (matchColumns == null || matchColumns.Count == 0) return (rows, new());

        string MatchKey(T entity) => string.Join('\u001f', matchColumns.Select(name => entity.GetType()
            .GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetValue(entity)?.ToString()?.Trim()));
        var lastRowOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows) lastRowOf[MatchKey(row.Entity!)] = row.Index;
        var writes = new List<SheetRow<T>>();
        var covered = new List<(SheetRow<T>, int)>();
        foreach (var row in rows)
        {
            var last = lastRowOf[MatchKey(row.Entity!)];
            if (last == row.Index) writes.Add(row);
            else covered.Add((row, last));
        }
        return (writes, covered);
    }

    private static void ReportCoveredRows<T>(ImportResultDto result, List<(SheetRow<T> Row, int By)> covered) where T : ManagedEntity
    {
        var failedRows = result.FailedRows.Select(r => r.RowIndex).ToHashSet();
        foreach (var (row, by) in covered)
        {
            if (!failedRows.Contains(by))
            {
                result.SuccessCount++;
                continue;
            }
            result.FailedRows.Add(new ImportFailedRowDto
            {
                RowIndex = row.Index,
                Reason = UiText.T("与第{0}行是同一条记录，以第{0}行为准，第{0}行导入失败。", by),
                RowData = row.Data
            });
            result.FailedCount++;
        }
    }

    /// <summary>
    /// 分块写入：每块一个事务；块内有行失败就回滚该块，改为逐行各开事务，失败行进明细。
    /// 回滚撤不掉规则和中间件对内存实体的改动，所以逐行重试用原始行重新解析出的实体，再装上匹配到的主键和版本。
    /// </summary>
    private async Task WriteAsync<T>(ExcelImporter.SheetContext<T> sheet, List<SheetRow<T>> rows, ImportResultDto result, string? viewCode)
        where T : ManagedEntity, new()
    {
        if (rows.Count == 0) return;
        var uow = ctx.Services.GetService<IUnitOfWorkManager>();

        var matched = new Dictionary<SheetRow<T>, (object? Id, string? ETag)>(ReferenceEqualityComparer.Instance);
        foreach (var row in rows)
        {
            var id = EntityIdHelper.GetIdValue(row.Entity!);
            matched[row] = (EntityIdHelper.IsDefaultIdValue(id) ? null : id, (row.Entity as IHasETag)?.ETag);
        }

        // 文件内排重已对整份文件做过，重新解析用空的排重表
        T Rebuild(SheetRow<T> row)
        {
            var fresh = new T();
            ExcelImporter.ParseRow(sheet, fresh, row.Source, ExcelImporter.CreateBatchDuplicateTracker(sheet));
            var (id, etag) = matched[row];
            if (id != null) LoadMatch(fresh, id, etag);
            return fresh;
        }

        Task InTransactionAsync(Func<Task> work, IEnumerable<T> entities)
            => uow != null ? uow.ExecuteTransactionAsync(work, entities.SelectMany(save.TransactionTypes).Distinct().ToArray()) : work();

        // 一次导入 = 一个保存作用域
        using var saveBatch = SaveBatch.Begin();
        foreach (var chunk in rows.Chunk(ChunkSize))
        {
            try
            {
                await InTransactionAsync(async () =>
                {
                    foreach (var row in chunk) await save.ApplyAsync(row.Entity!, viewCode);
                }, chunk.Select(row => row.Entity!));
                result.SuccessCount += chunk.Length;
                continue;
            }
            catch (Exception ex) when (uow != null)
            {
                Serilog.Log.Information(ex, "[Import] 本块 {Count} 条有行未通过，改为逐行写入", chunk.Length);
            }
            catch (Exception ex)
            {
                // 没有事务时不能重试：已写入的行无法撤回，整块记失败
                foreach (var row in chunk) Fail(result, row, RowFailureReason(row.Index, ex));
                continue;
            }

            foreach (var row in chunk)
            {
                try
                {
                    var fresh = Rebuild(row);
                    await InTransactionAsync(() => save.ApplyAsync(fresh, viewCode), new[] { fresh });
                    result.SuccessCount++;
                }
                catch (Exception ex)
                {
                    Fail(result, row, RowFailureReason(row.Index, ex));
                }
            }
        }
    }

    private static void Fail<T>(ImportResultDto result, SheetRow<T> row, ClientReason reason) where T : ManagedEntity
    {
        result.FailedRows.Add(ImportFailedRowDto.Of(row.Index, reason, row.Data));
        result.FailedCount++;
    }

    /// <summary>导入行失败原因：「第{n}行：」+ 映射器的分类文字（AppException 原文，其他固定文字；不含追踪号）。</summary>
    private ClientReason RowFailureReason(int rowIndex, Exception ex)
    {
        var r = _errorMapper.ReasonFor(ex, _logger, Component, $"import row {rowIndex}");
        return r with { Message = UiText.T("第{0}行：", rowIndex) + r.Message };
    }

    // ==========================================
    // 匹配已有记录与排重预取
    // ==========================================

    /// <summary>页面声明了匹配列时，把已有记录的主键和版本装到导入行上。装载不标脏，表格里改过的列仍会更新。</summary>
    private void AttachImportMatches<T>(PageView<T>? setting, IReadOnlyList<T> entities) where T : ManagedEntity, new()
    {
        var names = setting?.ViewMeta.ImportMatchProperties;
        if (names == null || names.Count == 0 || entities.Count == 0) return;
        if (ctx.Services.GetService<ISqlSugarClient>() == null) return;
        var db = ctx.Db(typeof(T));

        var columns = new PropertyInfo[names.Count];
        for (var i = 0; i < names.Count; i++)
        {
            var property = typeof(T).GetProperty(names[i], BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property == null) return;
            columns[i] = property;
        }

        if (ManagedPropertyRepository.Instance.GetIdentityProperty(typeof(T)) == null) return;

        foreach (var entity in entities)
        {
            var existing = DataQueryExecutor.ApplySoftDeleteFilter(db.Queryable<T>())
                .Where(EqualsColumns(columns, entity))
                .Take(1)
                .ToList()
                .FirstOrDefault();
            if (existing == null) continue;

            LoadMatch(entity, EntityIdHelper.GetIdValue(existing)!, (existing as IHasETag)?.ETag);
        }
    }

    /// <summary>匹配列相等。交给表达式翻译，不手写某个库的参数前缀。</summary>
    private static Expression<Func<T, bool>> EqualsColumns<T>(PropertyInfo[] columns, T entity)
    {
        var row = Expression.Parameter(typeof(T), "row");
        Expression? body = null;
        foreach (var column in columns)
        {
            var equal = Expression.Equal(
                Expression.Property(row, column),
                Expression.Constant(column.GetValue(entity), column.PropertyType));
            body = body == null ? equal : Expression.AndAlso(body, equal);
        }
        return Expression.Lambda<Func<T, bool>>(body!, row);
    }

    /// <summary>把匹配到的已有记录的主键和版本装到导入行上。装载不标脏，表格里改过的列仍会更新。</summary>
    private static void LoadMatch<T>(T entity, object id, string? etag) where T : ManagedEntity
    {
        var properties = ManagedPropertyRepository.Instance;
        var identity = properties.GetIdentityProperty(typeof(T))
            ?? throw new InvalidOperationException($"{typeof(T).Name} has no identity property.");
        entity.LoadPropertyValue(identity, id);
        var etagProperty = properties.GetProperties(typeof(T))
            .FirstOrDefault(p => string.Equals(p.Name, nameof(IHasETag.ETag), StringComparison.Ordinal));
        if (etagProperty != null && etag != null)
            entity.LoadPropertyValue(etagProperty, etag);
    }

    /// <summary>
    /// 按本次导入键批量探测库中已存在的排重列，供 <see cref="NotDuplicateRule"/> 走内存命中。
    /// 探测次数随导入键分块，与底表总行数无关。
    /// </summary>
    private IDisposable? BeginDuplicateProbe<T>(PageView<T>? setting, IReadOnlyList<T> entities) where T : ManagedEntity, new()
    {
        var db = ctx.Services.GetService<ISqlSugarClient>();
        if (db == null) return null;

        var rules = NotDuplicateLookup.ResolveRules(setting);
        if (rules.Count == 0) return null;

        return NotDuplicateLookup.Use(NotDuplicateLookup.Prefetch(db, rules, entities));
    }
}

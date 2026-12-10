using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Time;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Time;
using ACLPlugins.Data.Operations.Services;
using ACLPlugins.Data.Operations.Utils;
using ACLPlugins.Data.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;
using SqlSugar;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 取数与结果装配：列表、导出、集合选择字段共用。
/// 顺序：页面 FilterParsing → FetchData 接管或建查询（行范围、软删、OnQuerying、filter、关键字、排序）→ 读行 → 预加载 → 路径投影 → OnFetched → 无权子表置空 → 封闭图。
/// </summary>
internal sealed class DataQueryExecutor(OperationContext ctx)
{
    private readonly EagerLoadExecutor _eagerLoader = new();

    /// <summary>前端给的页码页大小都要经过这里限制，列表和导出当前页共用。</summary>
    public static (int Index, int Size) ClampPage(int pageIndex, int pageSize)
        => (PageLimits.ClampPageIndex(pageIndex), PageLimits.ClampPageSize(pageSize, 20));

    public async Task<PagedResult<object>> PageAsync<T>(DataQuery query) where T : ManagedEntity, new()
    {
        var page = query.Page ?? throw new InvalidOperationException("Paged read requires a page.");
        var (rows, total) = await ReadAsync<T>(query);
        return new PagedResult<object>
        {
            Items = rows.Cast<object>().ToList(),
            Total = total,
            PageIndex = page.Index,
            PageSize = page.Size
        };
    }

    /// <summary>筛选、排序都套好的查询；页面 FetchData 接管时 <see cref="Fetched"/> 是已按行范围和勾选 Id 过滤的内存行，<see cref="Queryable"/> 为空。</summary>
    private sealed record PreparedRead<T>(
        ISqlSugarClient Db, DataQuery Query, PageView<T>? Setting, List<string>? Includes,
        IReadOnlyDictionary<string, string>? Columns, ISugarQueryable<T>? Queryable, List<T>? Fetched) where T : ManagedEntity, new();

    /// <summary>
    /// 列表、导出当前页的读取路径（行数有上限）。页面 FetchData 接管时，行范围、分页改在内存里做。
    /// 按勾选 Id 读取走 <see cref="ReadBatchesAsync{T}"/>。
    /// </summary>
    public async Task<(List<T> Rows, int Total)> ReadAsync<T>(DataQuery query) where T : ManagedEntity, new()
    {
        if (query.Ids != null)
            throw new InvalidOperationException("Reading by selected ids goes through ReadBatchesAsync.");
        var read = await PrepareReadAsync<T>(query);
        if (read.Fetched is { } fetched)
        {
            var count = fetched.Count;
            if (query.Page is { } p)
                fetched = fetched.Skip((p.Index - 1) * p.Size).Take(p.Size).ToList();
            await FinishAsync(read.Db, fetched, read.Setting, query);
            return (fetched, count);
        }

        // 本次读出的实体懒加载走本容器的行范围（不落到全局加载器）
        using var lazyScope = EntityRuntime.UseLazyLoader(ctx.LazyLoader);
        List<T> result;
        int total;
        using (ManagedEntity.SuspendTracking())
        {
            if (query.Page is { } page)
            {
                RefAsync<int> pageTotal = 0;
                result = await read.Queryable!.ToPageListAsync(page.Index, page.Size, pageTotal);
                total = pageTotal.Value;
            }
            else
            {
                result = await read.Queryable!.ToListAsync();
                total = result.Count;
            }
        }
        await LoadRelatedAsync(read, result);
        return (result, total);
    }

    /// <summary>
    /// 不限行数的读取（导出全部、导出勾选）：先按筛选和排序只查 Id，再按 <see cref="SqlInList.MaxItems"/> 一批加载整行、子表和路径投影。
    /// 每批的 IN 都在各库上限内，内存里只有一批实体；顺序与 Id 查询一致。
    /// </summary>
    public async IAsyncEnumerable<List<T>> ReadBatchesAsync<T>(DataQuery query,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        where T : ManagedEntity, new()
    {
        var read = await PrepareReadAsync<T>(query);
        if (read.Fetched is { } fetched)
        {
            await FinishAsync(read.Db, fetched, read.Setting, query);
            yield return fetched;
            yield break;
        }

        var idProp = typeof(T).GetProperty("Id", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
            ?? throw new InvalidOperationException($"{typeof(T).Name} has no Id property and cannot be read in batches.");
        var queryable = read.Queryable!;
        if (query.Ids != null)
        {
            var typedIds = ConvertSelectedIds(query.Ids, idProp.PropertyType);
            if (typedIds.Count == 0) yield break;
            queryable = queryable.Where(SqlInList.ContainsExpression<T>(idProp, typedIds));
        }

        var ids = await SelectIdsAsync(queryable, idProp, cancellationToken);
        foreach (var chunk in ids.Chunk(SqlInList.MaxItems))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return await LoadBatchAsync(read, idProp, chunk, cancellationToken);
        }
    }

    /// <summary>集合选择字段：经父页面的查询钩子和行范围读出父记录，再只装载这一个聚合子列表。</summary>
    public async Task<SelectionFieldSnapshot> ReadSelectionAsync<T>(string id, string field, string? viewCode) where T : ManagedEntity, new()
    {
        var page = ctx.Pages.Resolve<T>(ctx.Services, viewCode)?.ViewMeta
            ?? throw new NotFoundException("选择字段所在页面不存在。");
        var property = page.ListProperties.Concat(page.DetailProperties)
            .FirstOrDefault(p => string.Equals(p.PropertyName, field, StringComparison.OrdinalIgnoreCase) && p.Selection?.Storage == "collection")
            ?? throw new NotFoundException("页面未声明此集合选择字段。");
        var binding = property.Selection!;
        var list = ManagedPropertyRepository.Instance.GetProperties(typeof(T)).OfType<IListProperty>()
            .Single(p => p.Name == property.PropertyName && p.IsAggregate);
        if (list.ListEntityType != binding.ChildType) throw new InvalidOperationException("Collection selection type mismatch.");
        var identity = ManagedPropertyRepository.Instance.GetIdentityProperty(typeof(T))!;
        object key;
        try { key = identity.PropertyType == typeof(Guid) ? Guid.Parse(id) : identity.Coerce(id) ?? throw new ArgumentException(); }
        catch (Exception error) when (error is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            throw new InvalidRequestException("父记录主键无效。");
        }
        if (ManagedEntity.IsEmptyKey(key)) throw new InvalidRequestException("请先保存父记录。");
        var text = Convert.ToString(key, CultureInfo.InvariantCulture)!.Replace("'", "''");
        // Reuse the parent page's querying hooks and all normal row scopes. Nothing is included here.
        var parents = await PageAsync<T>(new DataQuery
        {
            ViewCode = viewCode,
            Filter = $"{identity.Name} eq '{text}'",
            Page = (1, 1),
            SkipEagerLoad = DataQuery.NameSet(page.EagerLoadProperties)
        });
        if (parents.Items.Count != 1 || !Equals(((T)parents.Items[0]).GetId(), key)) throw new NotFoundException("父记录不存在或无权查看。");
        var parent = (T)parents.Items[0];
        var db = ctx.Db(typeof(T));
        // The compiled aggregate field controls the only permitted include. A partial row scope fails closed.
        await _eagerLoader.ExecuteAsync(db, new List<T> { parent }, new List<string> { property.PropertyName }, ctx.Services, requireComplete: true);
        var rows = ((IEnumerable)parent.GetPropertyValue(list)!).Cast<ManagedEntity>().ToList();
        await RefPropertyDataLoader.LoadAsync(db, rows, ctx.Services);
        EntityUtcTime.MarkUtc(list.ListEntityType, rows, PageViewLocator.GetMeta(list.ListEntityType.Name));
        ClosedGraph.SealUnloadedNavigations(rows);
        return new(rows.Cast<object>().ToArray(), true);
    }

    /// <summary>按一批 Id 加载整行并补齐关联。懒加载作用域是 AsyncLocal，迭代器每次 yield 后会丢，所以每批各开一个。</summary>
    private async Task<List<T>> LoadBatchAsync<T>(PreparedRead<T> read, PropertyInfo idProp, object[] ids,
        CancellationToken cancellationToken = default) where T : ManagedEntity, new()
    {
        using var lazyScope = EntityRuntime.UseLazyLoader(ctx.LazyLoader);
        var queryable = await VisibleRowsAsync<T>(ctx, read.Db);
        List<T> loaded;
        using (ManagedEntity.SuspendTracking())
        {
            loaded = await queryable.Where(SqlInList.ContainsExpression<T>(idProp, ids)).ToListAsync(cancellationToken);
        }
        var position = new Dictionary<object, int>(ids.Length);
        for (var i = 0; i < ids.Length; i++) position[ids[i]] = i;
        var rows = loaded.OrderBy(r => position[idProp.GetValue(r)!]).ToList();
        await LoadRelatedAsync(read, rows);
        return rows;
    }

    /// <summary>当前用户可读的行（行范围过滤 + 软删除过滤）；列表、导出和同主键扩展页的宿主检查共用此规则。</summary>
    internal static Task<ISugarQueryable<T>> VisibleRowsAsync<T>(OperationContext ctx, ISqlSugarClient db) where T : ManagedEntity, new()
        => EntityRowFilters.ApplyAsync(ApplySoftDeleteFilter(db.Queryable<T>()), ctx.Services);

    /// <summary>按主键判断当前用户能否读到这一行。</summary>
    internal static async Task<bool> IsVisibleAsync<T>(OperationContext ctx, object id) where T : ManagedEntity, new()
    {
        var db = ctx.Db(typeof(T));
        var rows = await VisibleRowsAsync<T>(ctx, db);
        return await rows.Where($"{Dialects.SqlDialectFactory.PrimaryKey(db, typeof(T))} = @id", new { id }).AnyAsync();
    }

    private async Task LoadRelatedAsync<T>(PreparedRead<T> read, List<T> rows) where T : ManagedEntity, new()
    {
        foreach (var row in rows) row.MarkOld();
        if (rows.Count > 0 && read.Includes?.Count > 0)
            await _eagerLoader.ExecuteAsync(read.Db, rows, read.Includes, ctx.Services);
        BlankSkippedEagerLists(rows, read.Query.SkipEagerLoad);
        await FinishAsync(read.Db, rows, read.Setting, read.Query, read.Columns);
    }

    private static readonly MethodInfo SelectIdsMethod =
        typeof(DataQueryExecutor).GetMethod(nameof(SelectIdsGenericAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static Task<List<object>> SelectIdsAsync<T>(ISugarQueryable<T> query, PropertyInfo idProp, CancellationToken cancellationToken)
        => (Task<List<object>>)SelectIdsMethod.MakeGenericMethod(typeof(T), idProp.PropertyType).Invoke(null, [query, idProp, cancellationToken])!;

    private static async Task<List<object>> SelectIdsGenericAsync<T, TKey>(ISugarQueryable<T> query, PropertyInfo idProp, CancellationToken cancellationToken)
    {
        var x = Expression.Parameter(typeof(T), "x");
        var ids = await query.Select(Expression.Lambda<Func<T, TKey>>(Expression.Property(x, idProp), x)).ToListAsync(cancellationToken);
        return ids.Select(id => (object)id!).ToList();
    }

    private async Task<PreparedRead<T>> PrepareReadAsync<T>(DataQuery query) where T : ManagedEntity, new()
    {
        var db = ctx.Db(typeof(T));
        var setting = ctx.Pages.Resolve<T>(ctx.Services, query.ViewCode);
        var filter = query.Filter;
        var includes = query.Includes?.ToList();
        if (setting != null)
        {
            filter = await setting.ExecuteOnFilterParsingAsync(filter, ctx.Services);
        }

        if (!string.IsNullOrWhiteSpace(filter) &&
            ctx.Services.GetService(typeof(ILocalClock)) is ILocalClock clock)
        {
            var utcFields = EntityUtcTime.GetUtcFields(typeof(T), setting?.ViewMeta);
            if (utcFields.Count > 0)
                filter = LocalTimeFilter.ToUtc(filter, utcFields, await clock.GetLocalTimeZoneAsync());
        }

        if (setting != null)
        {
            var overrideData = await setting.ExecuteFetchDataAsync(filter, ctx.Services);
            if (overrideData != null)
            {
                var rows = await EntityRowFilters.FilterAsync(overrideData, ctx.Services);
                if (query.Ids != null)
                {
                    var idSet = new HashSet<string>(query.Ids.Select(NormalizeSelectedId).OfType<string>(), StringComparer.OrdinalIgnoreCase);
                    rows = rows.Where(e => EntityIdHelper.GetIdValue(e) is { } id && idSet.Contains(id.ToString()!)).ToList();
                }
                return new PreparedRead<T>(db, query, setting, includes, null, null, rows);
            }

            MergeViewEagerIncludes(setting.ViewMeta, ref includes, query.SkipEagerLoad);
        }

        var queryable = await VisibleRowsAsync<T>(ctx, db);

        if (setting != null)
        {
            var dummyQuery = Enumerable.Empty<T>().AsQueryable();
            var linqQuery = setting.ExecuteOnQuerying(dummyQuery, filter, ctx.Services);
            if (linqQuery != null && !ReferenceEquals(linqQuery, dummyQuery))
                foreach (var expr in FilterParser.ExtractWhereExpressions<T>(linqQuery.Expression))
                    queryable = queryable.Where(expr);
        }

        // 页面自己处理的参数已交给 OnQuerying；路径投影列翻译成子查询
        var columns = RefPropertyDataLoader.Columns(db, typeof(T), ctx.Services);
        filter = FilterParser.RemoveParameters<T>(filter, setting?.ViewMeta?.FilterParameters);
        queryable = FilterParser.ApplyFilter(queryable, filter, columns);
        queryable = FilterParser.ApplyKeywordSearch(queryable, query.Keyword, query.SearchFields?.ToList(), columns);

        // 参数 orderBy 优先，否则用 DefaultSortRules，最后 Id ASC 保证顺序可还原
        var rules = setting?.ViewMeta?.DefaultSortRules;
        var sort = !string.IsNullOrWhiteSpace(query.OrderBy) ? query.OrderBy
            : rules?.Count > 0 ? string.Join(", ", rules.Select(r => $"{r.PropertyName} {(r.IsAscending ? "ASC" : "DESC")}"))
            : "Id ASC";
        queryable = queryable.OrderBy(RefPropertyDataLoader.OrderBy(db, typeof(T), sort, columns));
        return new PreparedRead<T>(db, query, setting, includes, columns, queryable, null);
    }

    /// <summary>行交出前的最后几步，库里查的和 FetchData 给的都走这里。</summary>
    private async Task FinishAsync<T>(ISqlSugarClient db, List<T> rows, PageView<T>? setting, DataQuery query,
        IReadOnlyDictionary<string, string>? columns = null) where T : ManagedEntity, new()
    {
        await RefPropertyDataLoader.LoadAsync(db, rows, ctx.Services, columns);
        EntityUtcTime.MarkUtc(typeof(T), rows, setting?.ViewMeta);
        if (setting != null)
            await setting.ExecuteOnFetchedAsync(rows, ctx.Services);
        ClosedGraph.BlankDeniedChildLists(rows, query.DeniedChildEntities);
        ClosedGraph.SealUnloadedNavigations(rows);
    }

    /// <summary>合并视图显式 <c>EagerLoadProperties</c>（与 BindChild 无关）。</summary>
    private static void MergeViewEagerIncludes(EntityViewMeta? viewMeta, ref List<string>? includes, IReadOnlySet<string>? skipEager)
    {
        if (viewMeta?.EagerLoadProperties == null || viewMeta.EagerLoadProperties.Count == 0) return;
        includes ??= new List<string>();
        foreach (var p in viewMeta.EagerLoadProperties)
        {
            if (string.IsNullOrWhiteSpace(p) || skipEager?.Contains(p) == true) continue;
            if (!includes.Contains(p, StringComparer.OrdinalIgnoreCase))
                includes.Add(p);
        }
    }

    private static void BlankSkippedEagerLists<T>(List<T> items, IReadOnlySet<string>? skipEager) where T : ManagedEntity
    {
        if (skipEager == null || skipEager.Count == 0 || items.Count == 0) return;
        foreach (var name in skipEager)
        {
            var prop = typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (prop == null || !prop.CanWrite) continue;
            var t = prop.PropertyType;
            var isList = t.IsGenericType && typeof(IEnumerable).IsAssignableFrom(t) && t != typeof(string);
            foreach (var item in items)
                prop.SetValue(item, isList ? Activator.CreateInstance(t) : null);
        }
    }

    private static string? NormalizeSelectedId(object? id)
    {
        if (id == null) return null;
        if (id is JsonElement je)
        {
            return je.ValueKind switch
            {
                JsonValueKind.String => je.GetString(),
                JsonValueKind.Number => je.ToString(),
                _ => je.ToString()
            };
        }

        return id.ToString();
    }

    private static List<object> ConvertSelectedIds(IEnumerable<object> selectedIds, Type idType)
    {
        var underlying = Nullable.GetUnderlyingType(idType) ?? idType;
        var result = new List<object>();
        foreach (var id in selectedIds)
        {
            var raw = NormalizeSelectedId(id);
            if (string.IsNullOrWhiteSpace(raw)) continue;

            try
            {
                result.Add(Convert.ChangeType(raw, underlying));
            }
            catch
            {
                // 无法转换的 Id 跳过，避免整批导出失败
            }
        }

        return result;
    }

    /// <summary>执行查询的这条连接是否已挂 ISoftDelete 表过滤器。</summary>
    internal static bool HasSoftDeleteTableFilter(ISqlSugarClient db)
        => db.QueryFilter?.GetFilterList?.Any(IsSoftDeleteFilterItem) == true;

    private static bool IsSoftDeleteFilterItem(object? f)
        => f != null && f.GetType().Name.StartsWith("TableFilterItem", StringComparison.Ordinal)
           && f.GetType().IsGenericType && f.GetType().GetGenericArguments()[0] == typeof(ISoftDelete);

    /// <summary>软删除实体查询保障：若当前连接已挂载 ISoftDelete 全局表过滤器，不再重复追加 WHERE IsDeleted = 0。</summary>
    internal static ISugarQueryable<T> ApplySoftDeleteFilter<T>(ISugarQueryable<T> query) where T : ManagedEntity
    {
        if (!EntityDeleteBehavior.UsesSoftDelete(typeof(T)) || HasSoftDeleteTableFilter(query.Context))
            return query;

        var param = Expression.Parameter(typeof(T), "x");
        var lambda = Expression.Lambda<Func<T, bool>>(
            Expression.Equal(Expression.Property(param, nameof(ISoftDelete.IsDeleted)), Expression.Constant(false)), param);
        return query.Where(lambda);
    }
}

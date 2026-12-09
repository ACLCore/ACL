using System.Globalization;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Dialects;
using SqlSugar;

namespace ACLPlugins.Core.Content
{
    /// <summary>
    /// 列表查询（设计决定 0006）：页和总数只查模型索引表，交出一页 ItemId，内容行由调用方按主键取。
    /// 筛选、排序、组织过滤都落在这一张表上，库只需在它的索引之间选；连接内容表时，内容表上的组织条件
    /// 选择性估不准（MySQL 按默认猜测），会从内容表出发把整个组织排一遍。
    /// 单值字段打在索引表的列上，多值字段用 <c>ItemId IN (SELECT ItemId FROM SYS_CONTENT_VALUE ...)</c>。
    /// </summary>
    internal static class ContentIndexQuery
    {

        /// <summary>
        /// 每条真正执行的语句（页 SQL、总数 SQL 各算各的）最多绑定多少个参数。
        /// 超了在拼完 SQL、发给数据库之前抛 <see cref="ArgumentException"/>（接口层映射为参数错误），不自动拆分。
        /// </summary>
        public static readonly int MaxParametersPerStatement = SqlInList.MaxParameters;

        /// <summary>列表从这里起：模型的索引表。</summary>
        public static ISugarQueryable<ContentIndexRow> From(ISqlSugarClient db, ContentIndexTable table)
            => db.Queryable<ContentIndexRow>().AS(SqlDialectFactory.Of(db).PhysicalName(table.Name));

        /// <summary>返回 false 表示这个条件不可能命中，调用方直接给空页。</summary>
        public static bool TryApply(ref ISugarQueryable<ContentIndexRow> rows, ContentTypeDefinition? definition, ContentIndexTable table, ContentListQuery query)
        {
            var db = rows.Context;
            var n = 0;
            foreach (var (field, values) in Filters(query))
            {
                var name = "f" + n++ + "_";
                var texts = values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.Ordinal).ToList();
                // 显式给了空串 = 找这一字段没有值的项
                var wantsEmpty = values.Any(v => v != null && v.Length == 0);
                if (texts.Count == 0 && !wantsEmpty) continue;

                if (string.Equals(field, "code", StringComparison.OrdinalIgnoreCase) || string.Equals(field, "name", StringComparison.OrdinalIgnoreCase))
                {
                    var property = string.Equals(field, "code", StringComparison.OrdinalIgnoreCase) ? nameof(ContentIndexRow.Code) : nameof(ContentIndexRow.Name);
                    rows = Where(rows, Column(rows, property), texts.Cast<object?>().ToList(), false, name);
                    continue;
                }

                var defined = FindField(definition, field);
                if (defined == null) return false;
                if (table.Find(defined) is { } column)
                {
                    var typed = texts.Select(t => Typed(db, column.Kind, t)).Where(v => v != null).Distinct().ToList();
                    if (typed.Count == 0 && !wantsEmpty) return false;
                    rows = Where(rows, Column(rows, column.Name), typed, wantsEmpty, name);
                }
                else if (ContentIndexTable.IsMultiValue(defined.FieldDefinition.Name) && defined.GetSettings<ContentPartFieldSettings>().Filterable)
                    rows = WhereValues(rows, FieldId(defined), texts.Select(ContentValueLayout.IndexText).Distinct(StringComparer.Ordinal).Cast<object?>().ToList(), wantsEmpty, name);
                else
                    return false;
            }
            return true;
        }

        /// <summary>按实际生成的 SQL 参数个数校验预算（含组织/企业、类型、分页等全部参数）。</summary>
        internal static void EnsureParameterBudget(int actual)
        {
            if (actual > MaxParametersPerStatement)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                    "筛选条件太多，超过单次查询的上限，请减少筛选列或取值。");
        }

        internal static void EnsureParameterBudget<T>(ISugarQueryable<T> rows)
            => EnsureParameterBudget(rows.ToSql().Value?.Count ?? 0);

        /// <summary>
        /// 在模型索引表上执行排序、分页与有上限的总数统计（<see cref="ContentListQuery.MaxCountedTotal"/>），返回按页序排列的 ItemId。
        /// 缺失排序字段值的行恒排在末尾；<paramref name="build"/> 每次须构造独立查询对象，避免被原地修改。
        /// </summary>
        public static async Task<(List<long> Ids, int Total, bool TotalCapped)> PageAsync(
            Func<ISugarQueryable<ContentIndexRow>> build,
            ContentTypeDefinition? definition,
            ContentIndexTable table,
            ContentListQuery query,
            int skip,
            int take,
            CancellationToken cancellationToken = default)
        {
            var sortColumn = SortColumn(table, definition, query);
            var requested = query.Sort?.Trim();
            // 不认识的、不在索引表上的字段：按编码升序
            var fallback = sortColumn == null && !string.IsNullOrEmpty(requested) && !IsBuiltin(requested);
            var direction = query.Descending && !fallback ? "DESC" : "ASC";
            var probe = build();
            string Col(string name) => Column(probe, name);
            var code = Col(nameof(ContentIndexRow.Code));
            var key = Col(ContentIndexTable.Key);
            List<long> page;
            if (sortColumn == null)
            {
                var name = !fallback && string.Equals(requested, "Name", StringComparison.OrdinalIgnoreCase) ? $"{Col(nameof(ContentIndexRow.Name))} {direction}, " : "";
                page = await SelectPage(probe.OrderBy($"{name}{code} {direction}, {key} {direction}"), skip, take, cancellationToken);
            }
            else
            {
                var column = Col(sortColumn.Name);
                page = await SelectPage(probe.Where(column + " IS NOT NULL").OrderBy($"{column} {direction}, {key} {direction}"), skip, take, cancellationToken);
                if (page.Count < take)
                {
                    // 有值的行一共几条：这一页有行时 = skip + 本页条数；一条都没有（翻过了头）才单独数一次
                    var valued = page.Count > 0 || skip == 0 ? skip + page.Count : await build().Where(column + " IS NOT NULL").CountAsync(cancellationToken);
                    var blank = build().Where(column + " IS NULL").OrderBy($"{code} ASC, {key} ASC");
                    page.AddRange(await SelectPage(blank, Math.Max(0, skip - valued), take - page.Count, cancellationToken));
                }
            }

            if (!query.IncludeTotal) return (page, -1, false);
            var (total, capped) = await CappedCountAsync(build(), cancellationToken);
            return (page, total, capped);
        }

        /// <summary>
        /// 字段的 SYS_CONTENT_FIELD.Id，随内容定义一起加载和缓存（定义保存后失效），查询时不再单独查库。
        /// 定义里的字段没有 Id 说明定义未保存，属于程序错误，直接抛出而不是悄悄跳过。
        /// </summary>
        public static long FieldId(ContentPartFieldDefinition field)
            => field.Id ?? throw new InvalidOperationException(
                $"字段 [{field.PartDefinition?.Name}.{field.Name}] 没有 FieldId：内容定义需先保存再使用。");

        /// <summary>数到上限再多一条就停：超过时返回上限并标记 capped。</summary>
        private static async Task<(int Total, bool Capped)> CappedCountAsync(ISugarQueryable<ContentIndexRow> rows, CancellationToken cancellationToken)
        {
            const int max = ContentListQuery.MaxCountedTotal;
            var counted = await rows.Context.Queryable(rows.Select(r => r.ItemId).Take(max + 1)).CountAsync(cancellationToken);
            return counted > max ? (max, true) : (counted, false);
        }

        private static Task<List<long>> SelectPage(ISugarQueryable<ContentIndexRow> rows, int skip, int take, CancellationToken cancellationToken)
        {
            EnsureParameterBudget(rows.QueryBuilder.Parameters?.Count ?? 0);
            return rows.Skip(skip).Take(take).Select(r => r.ItemId).ToListAsync(cancellationToken);
        }

        /// <summary>值列表条件，参数化；orEmpty 时这一列为 NULL 的行也算。</summary>
        private static ISugarQueryable<ContentIndexRow> Where(ISugarQueryable<ContentIndexRow> rows, string column, IReadOnlyList<object?> values, bool orEmpty, string name)
        {
            if (values.Count == 0) return rows.Where(column + " IS NULL");
            var condition = InList(rows.Context, column, values, name);
            return rows.Where(orEmpty ? $"({column} IS NULL OR {condition.Sql})" : condition.Sql, condition.Parameters.ToList());
        }

        /// <summary>多值字段：任一个值命中即算。空串找的是存了空串的项（值行 TextValue 为 NULL）。</summary>
        private static ISugarQueryable<ContentIndexRow> WhereValues(ISugarQueryable<ContentIndexRow> rows, long fieldId, IReadOnlyList<object?> texts, bool orEmpty, string name)
        {
            var db = rows.Context;
            var dialect = SqlDialectFactory.Of(db);
            string V(string property) => SqlDialectFactory.Column(db, typeof(ContentValueRecord), property);
            var text = V(nameof(ContentValueRecord.TextValue));
            var parameters = new List<SugarParameter> { new(Prefix(db) + name + "field", fieldId) };
            string match;
            if (texts.Count == 0) match = text + " IS NULL";
            else
            {
                var condition = InList(db, text, texts, name);
                parameters.AddRange(condition.Parameters);
                match = orEmpty ? $"({text} IS NULL OR {condition.Sql})" : condition.Sql;
            }
            var values = dialect.Identifier(db.EntityMaintenance.GetEntityInfo<ContentValueRecord>().DbTableName);
            return rows.Where($"{Column(rows, ContentIndexTable.Key)} IN (SELECT {V(nameof(ContentValueRecord.ItemId))} FROM {values}"
                + $" WHERE {V(nameof(ContentValueRecord.FieldId))} = {parameters[0].ParameterName} AND {match})", parameters);
        }

        // 筛选值一律走参数（不内联进 SQL 文本）：防注入，同样的筛选形状生成同样的 SQL。
        private static SqlInCondition InList(ISqlSugarClient db, string column, IReadOnlyList<object?> values, string name)
        {
            EnsureParameterBudget(values.Count);
            return SqlInList.Render(db, column, values, name);
        }

        private static string Prefix(ISqlSugarClient db) => db.Queryable<ContentItemRecord>().QueryBuilder.Builder.SqlParameterKeyWord;

        private static string Column(ISugarQueryable<ContentIndexRow> rows, string column) => SqlDialectFactory.Of(rows.Context).Identifier(column);

        /// <summary>筛选值按列的种类转成和写入时同样的表示；转不了的为 null（不可能命中）。</summary>
        private static object? Typed(ISqlSugarClient db, ContentIndexKind kind, string raw) => kind switch
        {
            ContentIndexKind.Number => decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var number) ? number : null,
            ContentIndexKind.Flag => bool.TryParse(raw, out var flag) ? flag : null,
            ContentIndexKind.At => ContentValueLayout.TryParseAt(raw, out var at) ? SqlDialectFactory.Of(db).TimeValue(at) : null,
            _ => ContentValueLayout.IndexText(raw)
        };

        /// <summary>按哪一列排序；Code/Name/没给/不在索引表上的返回 null（按内置列排序）。</summary>
        private static ContentIndexColumn? SortColumn(ContentIndexTable? table, ContentTypeDefinition? definition, ContentListQuery query)
        {
            var sort = query.Sort?.Trim();
            if (table == null || string.IsNullOrEmpty(sort) || IsBuiltin(sort)) return null;
            return FindField(definition, sort) is { } field ? table.Find(field) : null;
        }

        private static IEnumerable<(string Field, IReadOnlyList<string> Values)> Filters(ContentListQuery query)
        {
            if (query.Filters is { Count: > 0 })
            {
                // 同一字段多次筛选 = 各自独立的 AND 条件
                foreach (var filter in query.Filters)
                {
                    if (filter == null || string.IsNullOrWhiteSpace(filter.Field)) continue;
                    yield return (filter.Field.Trim(), filter.Values ?? Array.Empty<string>());
                }
            }
            else if (!string.IsNullOrWhiteSpace(query.FilterField) && !string.IsNullOrWhiteSpace(query.FilterValue))
                yield return (query.FilterField.Trim(), new[] { query.FilterValue });
        }

        private static bool IsBuiltin(string sort)
            => string.Equals(sort, "Code", StringComparison.OrdinalIgnoreCase) || string.Equals(sort, "Name", StringComparison.OrdinalIgnoreCase);

        private static ContentPartFieldDefinition? FindField(ContentTypeDefinition? definition, string field)
            => ContentValueIndex.OwnPart(definition)?.PartDefinition.Fields.FirstOrDefault(item =>
                string.Equals(item.Name, field, StringComparison.OrdinalIgnoreCase));
    }
}

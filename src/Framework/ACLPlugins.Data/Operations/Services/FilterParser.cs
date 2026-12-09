using ACLPlugins.Data.Operations.Services.Operators;
using SqlSugar;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;

namespace ACLPlugins.Data.Operations.Services
{
    /// <summary>
    /// 动态过滤器解析器，将前端条件字符串（如 <c>Name eq 'ABC' and Age gt 18</c>）转换为 SqlSugar 表达式树。
    /// 支持内置操作符（eq/neq/gt/ge/lt/le/like/startswith/endswith/in）及通过 <see cref="FilterOperators.Register"/> 扩展。
    /// </summary>
    public static class FilterParser
    {
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<(Type, string), PropertyInfo?> _propertyCache = new();

        // 不区分大小写的 "and" 分隔（容忍前端传入 AND / And / 多余空格），只在引号外面拆
        private static readonly Regex AndSeparator =
            new(@"\Gand\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // 支持 OData 函数语法：contains(Code, '1085') / startswith(Name, '伺服') / endswith(Code, '01')
        private static readonly Regex FunctionSyntaxRegex =
            new(@"^(contains|startswith|endswith)\s*\(\s*([a-zA-Z0-9_]+)\s*,\s*('(?:[^']|'')*'|""(?:[^""]|"""")*""|[^)]+)\s*\)$",
                RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// 解析标准 DSL 或 OData 函数（contains/startswith/endswith）过滤文本并附加到 SqlSugar 查询。
        /// 无法识别的格式、属性或操作符会直接抛出 <see cref="FilterSyntaxException"/>，不静默跳过。
        /// </summary>
        /// <param name="columns">不落库列的 SQL（列名 → 表达式，如路径投影的子查询）；其余属性按落库列翻译。</param>
        public static ISugarQueryable<T> ApplyFilter<T>(ISugarQueryable<T> query, string? filter,
            IReadOnlyDictionary<string, string>? columns = null) where T : class, new()
        {
            if (query is null) throw new ArgumentNullException(nameof(query));
            foreach (var predicate in BuildPredicates<T>(filter, columns))
                query = query.Where(predicate);
            return query;
        }

        private static readonly MethodInfo MappingColumn = typeof(SqlFunc).GetMethods()
            .Single(m => m.Name == nameof(SqlFunc.MappingColumn) && m.IsGenericMethod && m.GetParameters().Length == 1);

        private static Expression Column(ParameterExpression row, PropertyInfo prop, IReadOnlyDictionary<string, string>? columns)
            => columns != null && columns.TryGetValue(prop.Name, out var sql)
                ? Expression.Call(MappingColumn.MakeGenericMethod(prop.PropertyType), Expression.Constant(sql))
                : Expression.Property(row, prop);

        /// <summary>同一套条件作用在已经取出的行上。汇总页这类内存列表不再另写解析器。</summary>
        public static List<T> Filter<T>(IEnumerable<T> rows, string? filter) where T : class
        {
            if (rows is null) throw new ArgumentNullException(nameof(rows));
            IEnumerable<T> current = rows;
            foreach (var predicate in BuildPredicates<T>(filter))
            {
                var match = predicate.Compile();
                current = current.Where(match);
            }
            return current.ToList();
        }

        private static List<Expression<Func<T, bool>>> BuildPredicates<T>(string? filter, IReadOnlyDictionary<string, string>? columns = null) where T : class
        {
            var predicates = new List<Expression<Func<T, bool>>>();
            if (string.IsNullOrWhiteSpace(filter)) return predicates;

            foreach (var condition in SplitConditions(filter))
            {
                var trimmed = condition.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                string propName;
                string opName;
                string rawValue;

                var funcMatch = FunctionSyntaxRegex.Match(trimmed);
                if (funcMatch.Success)
                {
                    opName   = funcMatch.Groups[1].Value.ToLowerInvariant();
                    propName = funcMatch.Groups[2].Value;
                    rawValue = funcMatch.Groups[3].Value;
                }
                else
                {
                    var parts = trimmed.Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 3) throw new FilterSyntaxException(trimmed, "应为“属性 操作符 值”");

                    propName = parts[0];
                    opName   = parts[1].ToLowerInvariant();
                    rawValue = parts[2];
                }

                var key = (typeof(T), propName.ToLowerInvariant());
                var prop = _propertyCache.GetOrAdd(key, k =>
                    k.Item1.GetProperty(propName, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance));

                if (prop is null) throw new FilterSyntaxException(trimmed, $"[{typeof(T).Name}] 没有属性 {propName}");

                var op = FilterOperators.Find(opName);
                if (op is null) throw new FilterSyntaxException(trimmed, $"不支持的操作符 {opName}");

                var parameter    = Expression.Parameter(typeof(T), "x");
                var compareExpr  = op.Build(Column(parameter, prop, columns), prop.PropertyType, rawValue);

                if (compareExpr is null) throw new FilterSyntaxException(trimmed, "值无法解析");
                predicates.Add(Expression.Lambda<Func<T, bool>>(compareExpr, parameter));
            }

            return predicates;
        }

        /// <summary>
        /// 去掉页面自己处理的参数条件（如 <c>treeCategoryId eq 88</c>），其余条件原样拼回。
        /// 和 <typeparamref name="T"/> 字段同名的参数不去掉，免得把数据范围条件一并拿走。
        /// </summary>
        public static string? RemoveParameters<T>(string? filter, IEnumerable<string>? parameterNames)
        {
            if (string.IsNullOrWhiteSpace(filter) || parameterNames is null) return filter;

            var names = new HashSet<string>(
                parameterNames.Where(n => !string.IsNullOrWhiteSpace(n)
                    && typeof(T).GetProperty(n, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance) is null),
                StringComparer.OrdinalIgnoreCase);
            if (names.Count == 0) return filter;

            var kept = SplitConditions(filter)
                .Select(c => c.Trim())
                .Where(c => c.Length > 0 && !names.Contains(ConditionPropertyName(c)))
                .ToList();
            return kept.Count == 0 ? null : string.Join(" and ", kept);
        }

        private static string ConditionPropertyName(string condition)
        {
            var funcMatch = FunctionSyntaxRegex.Match(condition);
            if (funcMatch.Success) return funcMatch.Groups[2].Value;
            var space = condition.IndexOf(' ');
            return space < 0 ? condition : condition[..space];
        }

        /// <summary>
        /// 按 " and " 拆条件，引号里的内容（包括 '' 转义的单引号）原样保留，不会被拆开。
        /// </summary>
        internal static List<string> SplitConditions(string filter)
        {
            var result = new List<string>();
            var start = 0;
            char quote = '\0';
            for (var i = 0; i < filter.Length; i++)
            {
                var c = filter[i];
                if (quote != '\0')
                {
                    if (c != quote) continue;
                    if (i + 1 < filter.Length && filter[i + 1] == quote) { i++; continue; } // '' 转义
                    quote = '\0';
                    continue;
                }
                if (c == '\'' || c == '"') { quote = c; continue; }
                if (!char.IsWhiteSpace(c)) continue;

                var j = i;
                while (j < filter.Length && char.IsWhiteSpace(filter[j])) j++;
                var m = AndSeparator.Match(filter, j);
                if (m.Success)
                {
                    result.Add(filter.Substring(start, i - start));
                    start = m.Index + m.Length;
                    i = start - 1;
                }
            }
            // 引号没闭合必须拒绝：数据范围条件是直接拼在用户过滤后面的，不拒绝的话会被吞进引号里，范围就失效了。
            if (quote != '\0') throw new FilterSyntaxException(filter, "引号没有闭合");
            result.Add(filter.Substring(start));
            return result;
        }

        /// <summary>
        /// 按关键字搜索多个字段（字段之间 OR）。
        /// <para>整个 OR 组合成<b>一个</b> lambda 后作为单个 Where 附加，因此 SQL 中天然带括号，
        /// 不会把同一查询里其它 and 条件"传染"成 or。</para>
        /// </summary>
        public static ISugarQueryable<T> ApplyKeywordSearch<T>(
            ISugarQueryable<T> query, string? keyword, IEnumerable<string>? fields,
            IReadOnlyDictionary<string, string>? columns = null) where T : class, new()
        {
            if (query is null) throw new ArgumentNullException(nameof(query));

            var expression = BuildKeywordExpression<T>(keyword, fields, columns);
            return expression is null ? query : query.Where(expression);
        }

        /// <summary>
        /// 构建关键字搜索表达式：字符串字段用 Contains，其它类型在关键字可转换时用相等匹配，转换不了的字段跳过。
        /// 没有任何字段可匹配时返回 null（调用方应视为"不加条件"）。
        /// </summary>
        public static Expression<Func<T, bool>>? BuildKeywordExpression<T>(
            string? keyword, IEnumerable<string>? fields, IReadOnlyDictionary<string, string>? columns = null) where T : class, new()
        {
            if (string.IsNullOrWhiteSpace(keyword) || fields is null) return null;

            var text = keyword.Trim();
            var parameter = Expression.Parameter(typeof(T), "x");
            Expression? combined = null;

            foreach (var field in fields)
            {
                if (string.IsNullOrWhiteSpace(field)) continue;

                var key = (typeof(T), field.ToLowerInvariant());
                var prop = _propertyCache.GetOrAdd(key, k =>
                    k.Item1.GetProperty(field, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance));

                if (prop is null) continue;

                var condition = BuildKeywordCondition(Column(parameter, prop, columns), prop.PropertyType, text);
                if (condition is null) continue;

                combined = combined is null ? condition : Expression.OrElse(combined, condition);
            }

            return combined is null ? null : Expression.Lambda<Func<T, bool>>(combined, parameter);
        }

        private static readonly MethodInfo StringContainsMethod =
            typeof(string).GetMethod("Contains", new[] { typeof(string) })!;

        private static Expression? BuildKeywordCondition(Expression member, Type propType, string keyword)
        {
            if (propType == typeof(string))
                return Expression.Call(member, StringContainsMethod, Expression.Constant(keyword));

            var converted = Operators.FilterValueConverter.Convert(keyword, propType);
            return converted is null ? null : Expression.Equal(member, Expression.Constant(converted, propType));
        }

        /// <summary>
        /// 从扩展的 LINQ Expression 中提取所有的 Where 过滤条件表达式。
        /// 用于将 PageView.OnQuerying 返回的 LINQ 查询链转换为 SqlSugar 可用的条件列表。
        /// </summary>
        public static List<Expression<Func<T, bool>>> ExtractWhereExpressions<T>(Expression expression)
        {
            var list    = new List<Expression<Func<T, bool>>>();
            var current = expression;

            while (current is MethodCallExpression methodCall)
            {
                if (methodCall.Method.Name == "Where" && methodCall.Arguments.Count == 2)
                {
                    var lambda = methodCall.Arguments[1];
                    if (lambda is UnaryExpression unary && unary.Operand is Expression<Func<T, bool>> operand)
                        list.Add(operand);
                    else if (lambda is Expression<Func<T, bool>> direct)
                        list.Add(direct);
                }
                current = methodCall.Arguments[0];
            }

            list.Reverse();
            return list;
        }
    }
}

namespace ACLPlugins.Data.Operations.Services
{
    /// <summary>过滤条件无法识别。</summary>
    public sealed class FilterSyntaxException : ACLPlugins.Abstractions.Routing.AppException
    {

        public FilterSyntaxException(string condition, string reason)
            : base($"无法识别的过滤条件“{condition}”：{reason}。", ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest)
        {
        }
    }
}

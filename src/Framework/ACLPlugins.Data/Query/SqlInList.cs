using System.Linq.Expressions;
using System.Reflection;
using SqlSugar;

namespace ACLPlugins.Core.Framework
{
    /// <summary>一批 IN 的参数占位符（逗号分隔）和对应参数。</summary>
    public sealed record SqlInBatch(string Placeholders, IReadOnlyList<SugarParameter> Parameters);

    /// <summary>一条语句里的 IN 条件文本和要绑定的参数。</summary>
    public sealed record SqlInCondition(string Sql, IReadOnlyList<SugarParameter> Parameters);

    /// <summary>
    /// 值列表条件（<c>IN</c>）的各库上限：Oracle 一个 IN 最多 1000 项（ORA-01795），
    /// SQL Server 一条语句最多 2100 个参数，SQLite 历史上限 999 个变量。
    /// 手写 SQL 用 <see cref="Split"/> 或 <see cref="Render"/>；表达式查询用 <see cref="ContainsExpression{T}"/> 或 <c>list.Contains(x.Prop)</c>，
    /// 由 SqlSugar 按方言分组（SqlSugarInListBehaviorTests 守着）。SqlSugar 的 <c>In(list)</c> 不分组，已在 BannedSymbols.txt 禁用。
    /// </summary>
    public static class SqlInList
    {
        // 用 static readonly 而不是 const：插件单独编译，const 会被内联进插件程序集，改了上限插件不重编就不生效

        /// <summary>单个 IN、单批参数的项数。各库都能过。</summary>
        public static readonly int MaxItems = 900;

        /// <summary>一条语句最多绑定的参数个数：SQL Server 上限 2100，留出余量。</summary>
        public static readonly int MaxParameters = 2000;

        /// <summary>
        /// 按 <see cref="MaxItems"/> 分批生成参数，每批单独执行一条语句，结果由调用方合并。值的数量没有上界时用这个。
        /// 参数名为 方言前缀 + <paramref name="name"/> + 全局序号。
        /// </summary>
        public static IEnumerable<SqlInBatch> Split(ISqlSugarClient db, IReadOnlyList<object?> values, string name)
        {
            ArgumentNullException.ThrowIfNull(db);
            ArgumentNullException.ThrowIfNull(values);
            ArgumentException.ThrowIfNullOrEmpty(name);
            return SplitIterator(InstanceFactory.GetSqlbuilder(db.CurrentConnectionConfig).SqlParameterKeyWord, values, name);
        }

        private static IEnumerable<SqlInBatch> SplitIterator(string prefix, IReadOnlyList<object?> values, string name)
        {
            for (var start = 0; start < values.Count; start += MaxItems)
            {
                var end = Math.Min(values.Count, start + MaxItems);
                var names = new string[end - start];
                var parameters = new SugarParameter[end - start];
                for (var i = start; i < end; i++)
                {
                    names[i - start] = prefix + name + i;
                    parameters[i - start] = SqlParameters.Create(names[i - start], values[i]);
                }
                yield return new SqlInBatch(string.Join(",", names), parameters);
            }
        }

        /// <summary>
        /// 一条语句里的参数化 IN，超过 <see cref="MaxItems"/> 拆成 OR 连接的多组。
        /// 值超过 <see cref="MaxParameters"/> 时一条语句放不下，抛 <see cref="ArgumentOutOfRangeException"/>；
        /// 值来自用户输入时由调用方先校验并给出提示，值的数量没有上界时用 <see cref="Split"/>。
        /// </summary>
        public static SqlInCondition Render(ISqlSugarClient db, string column, IReadOnlyList<object?> values, string name)
        {
            ArgumentException.ThrowIfNullOrEmpty(column);
            ArgumentNullException.ThrowIfNull(values);
            if (values.Count > MaxParameters)
                throw new ArgumentOutOfRangeException(nameof(values), values.Count, $"一条语句最多绑定 {MaxParameters} 个参数");
            var parameters = new List<SugarParameter>(values.Count);
            var groups = new List<string>();
            foreach (var batch in Split(db, values, name))
            {
                groups.Add(column + " IN (" + batch.Placeholders + ")");
                parameters.AddRange(batch.Parameters);
            }
            var sql = groups.Count == 1 ? groups[0] : "(" + string.Join(" OR ", groups) + ")";
            return new SqlInCondition(sql, parameters);
        }

        /// <summary><c>x =&gt; values.Contains(x.Prop)</c>，属性类型在运行时才知道时用（如按勾选 Id 导出）。</summary>
        /// <exception cref="ArgumentException">某个值的类型与属性类型不一致。</exception>
        public static Expression<Func<T, bool>> ContainsExpression<T>(PropertyInfo property, IReadOnlyList<object?> values)
        {
            ArgumentNullException.ThrowIfNull(property);
            ArgumentNullException.ThrowIfNull(values);
            var type = property.PropertyType;
            var underlying = Nullable.GetUnderlyingType(type) ?? type;
            var typed = Array.CreateInstance(type, values.Count);
            for (var i = 0; i < values.Count; i++)
            {
                var value = values[i];
                var fits = value == null ? !type.IsValueType || underlying != type : underlying.IsInstanceOfType(value);
                if (!fits)
                    throw new ArgumentException($"第 {i} 个值（{value?.GetType().Name ?? "null"}）与属性 {property.Name} 的类型 {type.Name} 不一致", nameof(values));
                typed.SetValue(value, i);
            }
            var x = Expression.Parameter(typeof(T), "x");
            var contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [type],
                Expression.Constant(typed), Expression.Property(x, property));
            return Expression.Lambda<Func<T, bool>>(contains, x);
        }
    }
}

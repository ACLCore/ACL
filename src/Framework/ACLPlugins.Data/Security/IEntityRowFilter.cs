using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Data.Security
{
    /// <summary>
    /// 按实体登记的行过滤。插件在 DI 里登记 <c>IEntityRowFilter&lt;T&gt;</c>，框架在所有数据入口
    /// （DataOperations 查询、导出、保存、删除，FetchData 覆写结果，FieldData，Lookup）统一调用，
    /// 页面本身不再负责数据范围。
    /// </summary>
    public interface IEntityRowFilter<T> where T : class
    {
        /// <summary>返回当前用户能看到的行条件；返回 null 表示不限制。</summary>
        Task<Expression<Func<T, bool>>?> GetAsync(IServiceProvider sp);

        /// <summary>
        /// 保存时是否也用这个条件检查新值。条件只看行自身字段（如 OrgId）时为 true；
        /// 条件依赖别的表推导出来的集合（如“我能管的用户”），新建的行还不在集合里，应返回 false，
        /// 这时只检查改删前的原行，新值由该实体自己的保存中间件把关。
        /// </summary>
        bool CheckNewValues => true;
    }

    /// <summary>
    /// 按实体名登记的行过滤。软链接进多个插件的同名实体不是同一个 CLR 类型，
    /// 泛型 <see cref="IEntityRowFilter{T}"/> 只对登记时那份类型生效；这里按名字匹配、按列名建表达式，几份拷贝都过滤。
    /// </summary>
    public interface IEntityRowFilterByName
    {
        bool Accepts(Type entityType);

        /// <summary>返回 <c>Expression&lt;Func&lt;entityType, bool&gt;&gt;</c>；返回 null 表示不限制。</summary>
        Task<LambdaExpression?> GetAsync(Type entityType, IServiceProvider sp);

        /// <inheritdoc cref="IEntityRowFilter{T}.CheckNewValues"/>
        bool CheckNewValues => true;
    }

    public static class EntityRowFilters
    {
        /// <summary>这张表登记的全部过滤器（泛型的和按名字的）。</summary>
        public static IEnumerable<object> Registered<T>(IServiceProvider sp) where T : class
        {
            foreach (var f in sp.GetServices<IEntityRowFilter<T>>()) yield return f;
            foreach (var f in sp.GetServices<IEntityRowFilterByName>())
                if (f.Accepts(typeof(T))) yield return f;
        }

        /// <summary>把所有登记的条件用 AND 合并成一个；没有登记或全部不限制时返回 null。</summary>
        public static Task<Expression<Func<T, bool>>?> GetAsync<T>(IServiceProvider sp) where T : class
            => GetAsync<T>(sp, newValuesOnly: false);

        private static async Task<Expression<Func<T, bool>>?> GetAsync<T>(IServiceProvider sp, bool newValuesOnly) where T : class
        {
            if (DataAuthContext.IsLoadAll) return null;
            Expression<Func<T, bool>>? combined = null;
            foreach (var filter in sp.GetServices<IEntityRowFilter<T>>())
            {
                if (newValuesOnly && !filter.CheckNewValues) continue;
                var expr = await filter.GetAsync(sp);
                if (expr == null) continue;
                combined = combined == null ? expr : And(combined, expr);
            }
            foreach (var filter in sp.GetServices<IEntityRowFilterByName>())
            {
                if (!filter.Accepts(typeof(T))) continue;
                if (newValuesOnly && !filter.CheckNewValues) continue;
                var lambda = await filter.GetAsync(typeof(T), sp);
                if (lambda == null) continue;
                var expr = lambda as Expression<Func<T, bool>>
                    ?? throw new InvalidOperationException($"{filter.GetType().Name} 为 {typeof(T).Name} 返回的不是 Expression<Func<{typeof(T).Name}, bool>>。");
                combined = combined == null ? expr : And(combined, expr);
            }
            return combined;
        }

        public static async Task<ISugarQueryable<T>> ApplyAsync<T>(ISugarQueryable<T> query, IServiceProvider sp) where T : class
        {
            var expr = await GetAsync<T>(sp);
            return expr == null ? query : query.Where(expr);
        }

        public static async Task<bool> AllowsAsync<T>(T entity, IServiceProvider sp) where T : class
        {
            var expr = await GetAsync<T>(sp);
            return expr == null || expr.Compile()(entity);
        }

        /// <summary>保存新值时的检查：只用声明了 <see cref="IEntityRowFilter{T}.CheckNewValues"/> 的条件。</summary>
        public static async Task<bool> AllowsNewValueAsync<T>(T entity, IServiceProvider sp) where T : class
        {
            var expr = await GetAsync<T>(sp, newValuesOnly: true);
            return expr == null || expr.Compile()(entity);
        }

        /// <summary>在内存里过滤（FetchData 覆写、自定义数据源这类不走 SQL 的结果）。</summary>
        public static async Task<List<T>> FilterAsync<T>(IEnumerable<T> items, IServiceProvider sp) where T : class
        {
            var expr = await GetAsync<T>(sp);
            if (expr == null) return items.ToList();
            var predicate = expr.Compile();
            return items.Where(predicate).ToList();
        }

        /// <summary>非泛型入口：条目类型未知时按运行时类型过滤，类型不是 ManagedEntity 的原样返回。</summary>
        public static async Task<List<object>> FilterObjectsAsync(IEnumerable<object> items, Type entityType, IServiceProvider sp)
        {
            var method = typeof(EntityRowFilters).GetMethod(nameof(FilterUntypedAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(entityType);
            return await (Task<List<object>>)method.Invoke(null, new object[] { items, sp })!;
        }

        private static async Task<List<object>> FilterUntypedAsync<T>(IEnumerable<object> items, IServiceProvider sp) where T : class
        {
            var list = items.ToList();
            var expr = await GetAsync<T>(sp);
            if (expr == null) return list;
            var predicate = expr.Compile();
            return list.Where(o => o is not T t || predicate(t)).ToList();
        }

        public static Expression<Func<T, bool>> And<T>(Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
        {
            var param = left.Parameters[0];
            var body = new ReplaceParameter(right.Parameters[0], param).Visit(right.Body)!;
            return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(left.Body, body), param);
        }

        private sealed class ReplaceParameter : ExpressionVisitor
        {
            private readonly ParameterExpression _from;
            private readonly ParameterExpression _to;
            public ReplaceParameter(ParameterExpression from, ParameterExpression to) { _from = from; _to = to; }
            protected override Expression VisitParameter(ParameterExpression node) => node == _from ? _to : base.VisitParameter(node);
        }
    }
}

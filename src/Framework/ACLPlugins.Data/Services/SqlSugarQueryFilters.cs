using System.Linq.Expressions;
using ACLPlugins.Security;
using System.Security.Claims;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Core.Framework;
using SqlSugar;

namespace ACLPlugins.Data.Services
{
    /// <summary>
    /// 给一个会话自己的客户端写过滤器：每个库都写，组织与企业条件按本次会话写入。
    /// 客户端须用连接配置列表构造（单个 ConnectionConfig 构造的客户端，SqlSugar 列不出它的库）。
    /// </summary>
    public static class SqlSugarQueryFilters
    {
        public static T ApplyDefaults<T>(T client, IFilterExpressionSelector selector, string? orgId = null, string? enterpriseId = null) where T : ISqlSugarClient
        {
            var sel = selector ?? throw new ArgumentNullException(nameof(selector));
            ForEachConnection(client, c => AddOrgFilters(c, orgId, enterpriseId, sel));
            return client;
        }

        public static T ApplyForPrincipal<T>(T client, ClaimsPrincipal? principal, IFilterExpressionSelector selector) where T : ISqlSugarClient
        {
            var sel = selector ?? throw new ArgumentNullException(nameof(selector));
            // 显式系统会话（DataAuthContext.LoadAll）是唯一豁免。它在“查询时”判断（见 UnlessLoadAll），
            // 不在这里：服务常常先拿到客户端、之后才开 LoadAll（评审 #1）。
            if (principal?.Identity?.IsAuthenticated != true)
            {
                // 匿名（没有登录）：组织数据一律看不到（组织列 NOT NULL，全局是 '*'，所以是常量假）。
                // 登录、刷新令牌等入口显式开系统会话。每个库都一样，第二个库不能漏。
                ForEachConnection(client, c =>
                {
                    c.QueryFilter.Add(UnlessLoadAll<IHasOrg>(sel, it => false));
                    c.QueryFilter.Add(UnlessLoadAll<IHasSharedOrg>(sel, it => false));
                });
                return client;
            }
            var org = ReadClaim(principal, JwtAuthDefaults.OrgIdClaim);
            if (org == null)
            {
                var enterprise = ReadClaim(principal, JwtAuthDefaults.EnterpriseIdClaim);
                // 登录了却没有组织：不按“不限”处理，只给组织、企业都为 * 的全局行（与 OrgScope.IsSharedRowVisibleTo 同一规则；别的企业的全局行不给）（写入由 OrgScope 拒绝）；每个库都一样
                ForEachConnection(client, c =>
                {
                    c.QueryFilter.Add(UnlessLoadAll<IHasOrg>(sel, it => it.OrgId == IHasOrg.Global && it.EnterpriseId == IHasOrg.Global));
                    c.QueryFilter.Add(UnlessLoadAll(sel, OrgScope.SharedFilterFor<IHasSharedOrg>(null, enterprise)));
                });
                return client;
            }
            return ApplyDefaults(client, sel, org, ReadClaim(principal, JwtAuthDefaults.EnterpriseIdClaim));
        }

        /// <summary>
        /// 对客户端的每个库重建过滤器：软删 + 调用方给的组织条件。
        /// </summary>
        private static void ForEachConnection(ISqlSugarClient client, Action<ISqlSugarClient> orgFilters)
        {
            Reset(client, orgFilters);
            if (client is not ITenant tenant) return;
            foreach (var configId in tenant.GetCurrentConfigIds())
            {
                if (configId == client.CurrentConnectionConfig.ConfigId?.ToString()) continue;
                Reset(tenant.GetConnection(configId), orgFilters);
            }
        }

        private static void Reset(ISqlSugarClient connection, Action<ISqlSugarClient> orgFilters)
        {
            connection.QueryFilter = new QueryFilterProvider();
            connection.QueryFilter.AddTableFilter<ISoftDelete>(it => it.IsDeleted == false);
            orgFilters(connection);
        }

        /// <summary>
        /// 组织表按会话组织精确过滤；共享表的条件由 <see cref="OrgScope"/> 给出（本组织 + 全局 *）。
        /// 没有会话组织（后台、初始化）时不加组织条件。
        /// </summary>
        private static void AddOrgFilters(ISqlSugarClient client, string? orgId, string? enterpriseId, IFilterExpressionSelector sel)
        {
            var org = Normalize(orgId);
            if (org == null) return;
            var scope = OrgScope.ForSession(org, enterpriseId);
            client.QueryFilter.Add(UnlessLoadAll<IHasOrg>(sel, it => it.OrgId == org));
            var enterprise = scope.OwnEnterprise;
            client.QueryFilter.Add(UnlessLoadAll<IHasOrg>(sel, it => it.EnterpriseId == enterprise));
            client.QueryFilter.Add(UnlessLoadAll(sel, scope.SharedFilter<IHasSharedOrg>()!));
        }

        internal static SqlFilterItem UnlessLoadAll<T>(IFilterExpressionSelector selector, Expression<Func<T, bool>> condition) => new TableFilterItemUnlessLoadAll<T>(selector, condition);

        /// <summary>
        /// SqlSugar 拼 SQL 时用反射读过滤项的 <c>exp</c> 属性（类型名须以 TableFilterItem 开头）。
        /// 这里每次读取时才决定：系统会话给恒真 <c>it =&gt; true</c>，否则给原条件——SQL 里不出现常量假的 OR。
        /// </summary>
        internal sealed class TableFilterItemUnlessLoadAll<T> : TableFilterItem<T>
        {
            private readonly IFilterExpressionSelector _selector;
            private readonly Expression<Func<T, bool>> _condition;
            private readonly Expression<Func<T, bool>> _always;

            public TableFilterItemUnlessLoadAll(IFilterExpressionSelector selector, Expression<Func<T, bool>> condition) : base(condition)
            {
                _selector = selector;
                _condition = condition;
                // 参数名必须和原条件一致（SqlSugar 按参数名替换表别名）
                _always = Expression.Lambda<Func<T, bool>>(Expression.Constant(true), condition.Parameters);
            }

            // SqlSugar 通过反射按名字 "exp" 读取（QueryBuilder.AppendTableFilter / GetFilters / SubEnableTableFilter）
            private Expression exp
            {
                get
                {
                    try { return _selector.Select(_condition, _always) ?? _condition; }
                    catch { return _condition; }
                }
            }
        }

        private static string? ReadClaim(ClaimsPrincipal? principal, string claimType)
            => Normalize(principal?.FindFirst(claimType)?.Value);

        private static string? Normalize(string? value)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}

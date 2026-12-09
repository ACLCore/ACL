using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;
using ACLPlugins.Data;
using SqlSugar;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 绕过查询过滤器的唯一位置（I17）。规则本身在 <see cref="OrgScope"/>；这里对外只给是/否、计数或调用方自己给的键列，
    /// 不把别的组织的行交给调用方。
    /// </summary>
    public static class OrgScopeQueries
    {
        /// <summary>
        /// 按主键看库里存的行：存在且不在本会话可写范围内（别的组织/企业，或用户会话面对全局行）为 true。
        /// 只看实体上存的组织/企业，客户端带来的值不算。系统会话恒为 false。
        /// </summary>
        public static async Task<bool> IsStoredRowOutsideAsync<T>(this OrgScope scope, ISqlSugarClient db, object pkVal) where T : class, new()
        {
            if (scope.IsSystem || !typeof(IHasSharedOrg).IsAssignableFrom(typeof(T))) return false;
            var stored = await db.Queryable<T>().ClearFilter().In(pkVal).FirstAsync();
            return stored is IHasSharedOrg row && scope.IsOutside(row.OrgId, row.EnterpriseId);
        }

        /// <summary>该主键的行在所有组织里是否存在（区分“不存在”和“不在范围内”时用）。</summary>
        public static Task<bool> ExistsInAnyOrgAsync<T>(ISqlSugarClient db, object id) where T : class, new()
            => db.Queryable<T>().ClearFilter().In(id).AnyAsync();

        /// <summary>条件命中的行在所有组织里共有多少（按条件物理删除前核对用）。</summary>
        public static Task<int> CountInAnyOrgAsync<T>(ISqlSugarClient db, Expression<Func<T, bool>> condition) where T : class, new()
            => db.Queryable<T>().ClearFilter().Where(condition).CountAsync();

        /// <summary>
        /// 业务键是否已被占用（只给是/否）。includeDeleted：软删行仍占键，此时跨全部过滤器
        /// （保持现有行为：软删实体的唯一性跨组织）；否则按调用方库客户端的过滤器（会话范围）。
        /// </summary>
        public static Task<bool> IsKeyTakenAsync<T>(ISqlSugarClient db, Expression<Func<T, bool>> key, bool includeDeleted) where T : class, new()
            => KeyQuery<T>(db, includeDeleted).Where(key).AnyAsync();

        /// <summary>同上，条件用 SQL 片段（运行期才知道列的通用排重规则用）。</summary>
        public static bool IsKeyTaken<T>(ISqlSugarClient db, string whereSql, SugarParameter[] parameters, bool includeDeleted) where T : class, new()
            => KeyQuery<T>(db, includeDeleted).Where(whereSql, parameters).Any();

        /// <summary>
        /// 条件命中的行里，调用方指定的键列已被占用的值（每行只含这些列，按 columns 顺序）。
        /// 不返回实体，别的组织的其它列拿不到。
        /// </summary>
        public static List<object?[]> TakenValues<T>(ISqlSugarClient db, IReadOnlyList<string> columns, string whereSql, SugarParameter[] parameters, bool includeDeleted) where T : class, new()
        {
            if (columns.Count == 0) throw new ArgumentException("至少要一列。", nameof(columns));
            var table = KeyQuery<T>(db, includeDeleted).Where(whereSql, parameters).Select(string.Join(",", columns)).ToDataTable();
            var result = new List<object?[]>(table.Rows.Count);
            foreach (System.Data.DataRow row in table.Rows)
            {
                var values = new object?[columns.Count];
                for (var c = 0; c < columns.Count; c++)
                    values[c] = row[c] is DBNull ? null : row[c];
                result.Add(values);
            }
            return result;
        }

        private static ISugarQueryable<T> KeyQuery<T>(ISqlSugarClient db, bool includeDeleted) where T : class, new()
            => includeDeleted ? db.Queryable<T>().ClearFilter() : db.Queryable<T>();
    }
}

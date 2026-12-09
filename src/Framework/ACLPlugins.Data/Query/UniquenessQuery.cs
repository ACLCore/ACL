using System;
using System.Linq.Expressions;
using System.Threading.Tasks;
using SqlSugar;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 唯一性检查：软删行仍然占用业务键。只回答“键是否被占用”，不交出行
    /// （见 OrgScopeQueries.IsKeyTakenAsync）。业务列表、登录会话请继续走默认 QueryFilter。
    /// </summary>
    public static class UniquenessQuery
    {
        public static Task<bool> IsTakenAsync<T>(ISqlSugarClient db, Expression<Func<T, bool>> key) where T : class, new()
            => ACLPlugins.Security.OrgScopeQueries.IsKeyTakenAsync(db, key, EntityDeleteBehavior.UsesSoftDelete(typeof(T)));
    }
}

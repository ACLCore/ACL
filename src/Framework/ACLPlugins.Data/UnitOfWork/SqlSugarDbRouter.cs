using System;
using ACLPlugins.Core.Framework;
using SqlSugar;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 按 <see cref="DatabaseAttribute"/> 解析连接。仓储与工作单元拿到同一个连接对象，事务才能套住写入。
    /// 没有标 <see cref="DatabaseAttribute"/> 的实体回到根客户端（默认库）。
    /// 不能用 GetConnectionScope：它按线程找连接，会拿到别的会话的连接。
    /// </summary>
    internal static class SqlSugarDbRouter
    {
        public static ISqlSugarClient Resolve(ISqlSugarClient db, Type entityType)
        {
            var attr = (DatabaseAttribute?)Attribute.GetCustomAttribute(entityType, typeof(DatabaseAttribute));
            if (attr == null || string.IsNullOrWhiteSpace(attr.ConfigId))
                return (ISqlSugarClient)db.AsTenant();

            return db.AsTenant().GetConnection(attr.ConfigId);
        }
    }
}

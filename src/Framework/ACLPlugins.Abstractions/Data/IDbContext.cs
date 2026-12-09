using System;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 抽象数据库上下文接口，屏蔽具体底层 ORM (如 SqlSugar, EF Core 等)。
    /// 模块插件只需调用此接口进行数据表与实体的装配初始化。
    /// </summary>
    public interface IDbContext
    {
        /// <summary>
        /// 抽象初始化表结构方法 (CodeFirst 建表)
        /// </summary>
        void InitTables(params Type[] entityTypes);

        /// <summary>
        /// 原生 ORM 访问句柄 (应对极特殊场景)
        /// </summary>
        object NativeContext { get; }
    }
}

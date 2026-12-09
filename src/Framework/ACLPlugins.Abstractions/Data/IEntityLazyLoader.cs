using System.Collections.Generic;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 实体懒加载抽象。屏蔽底层 ORM 方言，实体模型仅依赖此接口完成关联数据的延迟查询。
    /// 不同 ORM（SqlSugar / EF Core / Dapper 等）各自提供实现，实现 ORM 无关。
    /// </summary>
    public interface IEntityLazyLoader
    {
        /// <summary>
        /// 按外键属性查询子实体集合（结构化参数：属性名 + 值，由具体 ORM 实现翻译成各自查询）。
        /// </summary>
        List<TEntity> QueryByForeignKey<TEntity>(string foreignKeyProperty, object? foreignKeyValue)
            where TEntity : class, new();

        /// <summary>
        /// 按主键 Id 查询单个实体，未命中返回 null。
        /// </summary>
        TEntity? QueryById<TEntity>(object? id)
            where TEntity : class, new();
    }
}

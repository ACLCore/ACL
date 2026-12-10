using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 非数据库持久化属性类型分类
    /// </summary>
    public enum NonDbPropertyKind
    {
        /// <summary>
        /// 关联实体导航（子父关系：N:1 或 1:1 实体）
        /// </summary>
        Navigation,

        /// <summary>
        /// 1:N 子表集合（子父关系：子列表）
        /// </summary>
        ChildList,

        /// <summary>
        /// 本行计算：只依赖本实体已装载字段（设计决定 0003）
        /// </summary>
        Virtual,

        /// <summary>
        /// 跨表路径字段：指向关联表上的数据库列，查询时通过 LEFT JOIN 读取（设计决定 0003）
        /// </summary>
        Path
    }

    /// <summary>
    /// 非数据库列契约接口。
    /// 凡是实现此接口的托管属性，底层 ORM（SqlSugar/EF）自动将其忽略（column.IsIgnore = true），
    /// 绝不映射为数据库物理表字段，开发者彻底免写 [NotMapped]。
    /// </summary>
    public interface INonDatabaseProperty : IManagedProperty
    {
        NonDbPropertyKind NonDbKind { get; }
    }
}

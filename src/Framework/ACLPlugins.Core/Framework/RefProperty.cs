using System;
using System.Collections.Generic;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 跨表引用属性：值来自关联表上的数据库列，查询时通过标量子查询读取（设计决定 0003）。
    /// </summary>
    public interface IRefProperty : INonDatabaseProperty
    {
        /// <summary>从本实体出发的引用链（不含末端列）。</summary>
        IReadOnlyList<IRefEntityProperty> Path { get; }

        /// <summary>目标数据库列。</summary>
        IManagedProperty Leaf { get; }
    }

    /// <summary>
    /// 跨表引用属性。不建本表列；列表、筛选、排序、导出由网关装载，业务只读。
    /// </summary>
    public class RefProperty<TProperty> : Property<TProperty>, IRefProperty
    {
        public NonDbPropertyKind NonDbKind => NonDbPropertyKind.Path;

        public IReadOnlyList<IRefEntityProperty> Path { get; }

        public IManagedProperty Leaf { get; }

        internal RefProperty(
            Type ownerType,
            string name,
            PropertyMetadata<TProperty> metadata,
            IReadOnlyList<IRefEntityProperty> path,
            IManagedProperty leaf)
            : base(ownerType, name, metadata)
        {
            Path = path;
            Leaf = leaf;
        }
    }
}

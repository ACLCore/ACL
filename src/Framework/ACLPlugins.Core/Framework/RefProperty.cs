using System;
using System.Collections.Generic;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 跨表引用属性：值来自已声明的引用实体链上的落库列，由读管道按标量子查询装载（设计决定 0003）。
    /// </summary>
    public interface IRefProperty : INonDatabaseProperty
    {
        /// <summary>从本实体出发的引用链（不含末端列）。</summary>
        IReadOnlyList<IRefEntityProperty> Path { get; }

        /// <summary>末端落库列。</summary>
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

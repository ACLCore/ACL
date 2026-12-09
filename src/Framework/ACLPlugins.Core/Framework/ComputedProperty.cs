using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 本行计算属性契约。跨表列用 <see cref="IRefProperty"/>（设计决定 0003）。
    /// </summary>
    public interface IComputedProperty : INonDatabaseProperty
    {
    }

    /// <summary>
    /// 本行计算属性：不入库，只读公式。跨表列用 <c>RegisterRefProperty</c>。
    /// </summary>
    public class ComputedProperty<TProperty> : Property<TProperty>, IComputedProperty
    {
        public NonDbPropertyKind NonDbKind => NonDbPropertyKind.Virtual;

        internal ComputedProperty(Type ownerType, string name, PropertyMetadata<TProperty> metadata)
            : base(ownerType, name, metadata)
        {
        }
    }
}

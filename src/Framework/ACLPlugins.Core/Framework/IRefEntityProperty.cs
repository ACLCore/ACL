using System;

namespace ACLPlugins.Core.Framework
{
    public interface IRefEntityProperty : INonDatabaseProperty
    {
        Type RefEntityType { get; }
        IRefIdProperty RefIdProperty { get; }
    }

    /// <summary>
    /// 关联实体引用属性（1:1 或 N:1）。
    /// 自动实现 INonDatabaseProperty，底层 ORM 不建物理列，JSON 自动忽略反向死循环。
    /// </summary>
    public class RefEntityProperty<TRefEntity> : Property<TRefEntity>, IRefEntityProperty where TRefEntity : class
    {
        public Type RefEntityType { get; }
        public IRefIdProperty RefIdProperty { get; }
        public NonDbPropertyKind NonDbKind => NonDbPropertyKind.Navigation;

        internal RefEntityProperty(Type ownerType, string name, PropertyMetadata<TRefEntity> metadata, Type refEntityType, IRefIdProperty refIdProperty)
            : base(ownerType, name, metadata)
        {
            RefEntityType = refEntityType;
            RefIdProperty = refIdProperty;
        }
    }
}

using System;

namespace ACLPlugins.Core.Framework
{
    public enum ReferenceType
    {
        Normal,
        Parent
    }

    public interface IRefIdProperty : IManagedProperty
    {
        ReferenceType ReferenceType { get; }
    }

    public class RefIdProperty<TProperty> : Property<TProperty>, IRefIdProperty
    {
        public ReferenceType ReferenceType { get; }

        internal RefIdProperty(Type ownerType, string name, PropertyMetadata<TProperty> metadata, ReferenceType referenceType)
            : base(ownerType, name, metadata)
        {
            ReferenceType = referenceType;
        }
    }
}

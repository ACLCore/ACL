using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 托管属性的非泛型契约。实体读写、仓库遍历、校验都走这里，不依赖 T。
    /// </summary>
    public interface IManagedProperty
    {
        string Name { get; }

        Type PropertyType { get; }

        Type OwnerType { get; }

        bool IsExtension { get; }

        bool IsReadOnly { get; }

        object? DefaultValue { get; }

        object? GetExtensionValue(ManagedEntity entity);

        /// <summary>
        /// 把外部值收成该属性声明的类型（含可空值类型的 default）。
        /// </summary>
        object? Coerce(object? value);

        void NotifyChanged(ManagedEntity entity, object? oldValue, object? newValue);
    }
}

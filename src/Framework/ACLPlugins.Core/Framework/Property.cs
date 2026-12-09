using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 强类型的属性描述符。泛型只服务业务侧 getter/setter；基础设施一律通过 <see cref="IManagedProperty"/>。
    /// </summary>
    public class Property<TProperty> : IManagedProperty, ACLPlugins.UI.Definition.ClientMetaModel.IViewProperty<TProperty>
    {
        public string Name { get; }

        public Type PropertyType => typeof(TProperty);

        public Type OwnerType { get; }

        public PropertyMetadata<TProperty> Metadata { get; }

        internal Property(Type ownerType, string name, PropertyMetadata<TProperty> metadata)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentNullException(nameof(name));

            OwnerType = ownerType ?? throw new ArgumentNullException(nameof(ownerType));
            Name = name;
            Metadata = metadata ?? new PropertyMetadata<TProperty>();
        }

        public bool IsExtension => Metadata?.ExtensionGetter != null;

        public bool IsReadOnly => Metadata.IsReadOnly;

        public object? DefaultValue => Metadata.DefaultValue;

        public object? GetExtensionValue(ManagedEntity entity)
        {
            if (Metadata?.ExtensionGetter != null)
                return Metadata.ExtensionGetter(entity);
            return null;
        }

        public object? Coerce(object? value)
        {
            if (value is TProperty)
                return value;

            var type = typeof(TProperty);
            var underlying = Nullable.GetUnderlyingType(type);

            if (value == null)
                return type.IsValueType && underlying == null ? default(TProperty) : default;

            var dest = underlying ?? type;
            if (dest.IsInstanceOfType(value))
                return value;

            return Convert.ChangeType(value, dest);
        }

        public void NotifyChanged(ManagedEntity entity, object? oldValue, object? newValue)
        {
            var callback = Metadata.PropertyChangedCallBack;
            if (callback == null)
                return;

            callback(entity, Cast(oldValue), Cast(newValue));
        }

        private TProperty Cast(object? value)
        {
            if (value is TProperty typed)
                return typed;
            var coerced = Coerce(value);
            return coerced is TProperty t ? t : default!;
        }
    }
}

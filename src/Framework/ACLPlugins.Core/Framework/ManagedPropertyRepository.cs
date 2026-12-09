using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 托管属性注册中心。按 OwnerType 登记；查询返回含基类的合并快照（弱键缓存，随插件类型回收）。
    /// </summary>
    public class ManagedPropertyRepository
    {
        public const string IdentityName = "Id";

        private static readonly Lazy<ManagedPropertyRepository> _instance =
            new(() => new ManagedPropertyRepository());

        public static ManagedPropertyRepository Instance => _instance.Value;

        private readonly ConditionalWeakTable<Type, List<IManagedProperty>> _propertiesByEntity = new();
        private readonly ConditionalWeakTable<Type, PropertySnapshot> _snapshotsByEntity = new();

        private ManagedPropertyRepository() { }

        public sealed record CachedPropertyValidation(string DisplayName, IReadOnlyList<ValidationAttribute> Attributes);

        public sealed class PropertySnapshot
        {
            private readonly Dictionary<IManagedProperty, IReadOnlyList<IManagedProperty>> _dependents;
            private readonly Dictionary<string, CachedPropertyValidation> _validations;

            public PropertySnapshot(
                IReadOnlyList<IManagedProperty> properties,
                IManagedProperty? identity,
                IRefIdProperty? parentRefId,
                Dictionary<IManagedProperty, IReadOnlyList<IManagedProperty>> dependents,
                Dictionary<string, CachedPropertyValidation> validations,
                HashSet<string> mappedColumns)
            {
                Properties = properties;
                Identity = identity;
                ParentRefId = parentRefId;
                _dependents = dependents;
                _validations = validations;
                _mappedColumns = mappedColumns;
            }

            public IReadOnlyList<IManagedProperty> Properties { get; }
            public IManagedProperty? Identity { get; }
            public IRefIdProperty? ParentRefId { get; }

            public IReadOnlyList<IManagedProperty> GetDependents(IManagedProperty refIdProperty)
                => _dependents.TryGetValue(refIdProperty, out var list) ? list : Array.Empty<IManagedProperty>();

            public CachedPropertyValidation? GetValidation(string propertyName)
                => _validations.TryGetValue(propertyName, out var v) ? v : null;

            private readonly HashSet<string> _mappedColumns;
            public bool IsMappedColumn(string propertyName) => _mappedColumns.Contains(propertyName);
        }

        internal void RegisterProperty(IManagedProperty property)
        {
            var list = _propertiesByEntity.GetValue(property.OwnerType, static _ => new List<IManagedProperty>());

            lock (list)
            {
                if (!list.Exists(p => p.Name == property.Name))
                    list.Add(property);
            }

            InvalidateSnapshots(property.OwnerType);
        }

        /// <summary>含基类链的已登记属性；同名以派生类为准。</summary>
        public IReadOnlyList<IManagedProperty> GetProperties(Type entityType)
        {
            if (entityType == null)
                return Array.Empty<IManagedProperty>();

            return GetSnapshot(entityType).Properties;
        }

        public IListProperty? FindListProperty(Type entityType, string name)
            => GetProperties(entityType).OfType<IListProperty>()
                .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));

        public IManagedProperty? GetIdentityProperty(Type entityType)
        {
            if (entityType == null)
                return null;

            return GetSnapshot(entityType).Identity;
        }

        public PropertySnapshot GetSnapshot(Type entityType)
        {
            EnsureTypeInitialized(entityType);
            return _snapshotsByEntity.GetValue(entityType, MergeChain);
        }

        private static void EnsureTypeInitialized(Type entityType)
        {
            for (var t = entityType; t != null && t != typeof(object); t = t.BaseType)
            {
                if (!typeof(ManagedEntity).IsAssignableFrom(t))
                    break;
                RuntimeHelpers.RunClassConstructor(t.TypeHandle);
            }
        }

        private PropertySnapshot MergeChain(Type entityType)
        {
            var chain = new List<Type>();
            for (var t = entityType; t != null && t != typeof(object); t = t.BaseType)
            {
                if (!typeof(ManagedEntity).IsAssignableFrom(t))
                    break;
                chain.Add(t);
            }

            var merged = new Dictionary<string, IManagedProperty>(StringComparer.Ordinal);
            for (var i = chain.Count - 1; i >= 0; i--)
            {
                if (!_propertiesByEntity.TryGetValue(chain[i], out var list))
                    continue;

                lock (list)
                {
                    foreach (var property in list)
                        merged[property.Name] = property;
                }
            }

            merged.TryGetValue(IdentityName, out var identity);
            var properties = merged.Values.ToList();
            var parentRefId = properties.OfType<IRefIdProperty>().FirstOrDefault(p => p.ReferenceType == ReferenceType.Parent);

            // 预计算每个外键变动时需要失效的导航与路径投影属性（O(1) 查找）
            var dependents = new Dictionary<IManagedProperty, IReadOnlyList<IManagedProperty>>();
            foreach (var fk in properties.OfType<IRefIdProperty>())
            {
                var deps = new List<IManagedProperty>();
                foreach (var prop in properties)
                {
                    if (prop is IRefEntityProperty reference && reference.RefIdProperty == fk)
                        deps.Add(prop);
                    else if (prop is IRefProperty path && path.Path[0].RefIdProperty == fk)
                        deps.Add(prop);
                }
                if (deps.Count > 0)
                    dependents[fk] = deps;
            }

            // 预缓存每个属性的 DisplayName、ValidationAttribute 列表以及是否为数据库映射列，避免每次赋值和更新时重复反射
            var validations = new Dictionary<string, CachedPropertyValidation>(StringComparer.Ordinal);
            var mappedColumns = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in properties)
            {
                var clrProp = entityType.GetProperty(prop.Name, BindingFlags.Public | BindingFlags.Instance);
                if (clrProp == null) continue;
                if (prop is not INonDatabaseProperty
                    && !prop.IsExtension
                    && !Attribute.IsDefined(clrProp, typeof(System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute)))
                    mappedColumns.Add(prop.Name);

                var displayAttr = clrProp.GetCustomAttribute<DisplayAttribute>(inherit: false);
                var displayName = displayAttr?.Name ?? prop.Name;
                var attrs = clrProp.GetCustomAttributes(typeof(ValidationAttribute), inherit: true)
                    .Cast<ValidationAttribute>()
                    .ToArray();
                if (attrs.Length > 0)
                    validations[prop.Name] = new CachedPropertyValidation(displayName, attrs);
            }

            return new PropertySnapshot(properties, identity, parentRefId, dependents, validations, mappedColumns);
        }

        private void InvalidateSnapshots(Type ownerType)
        {
            // ConditionalWeakTable 不可边枚举边改，先快照再删。
            var stale = _snapshotsByEntity
                .Where(entry => ownerType.IsAssignableFrom(entry.Key))
                .Select(entry => entry.Key)
                .ToList();

            foreach (var key in stale)
            {
                _snapshotsByEntity.Remove(key);
            }
        }
    }
}

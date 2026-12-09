using System;
using System.Reflection;
using ACLPlugins.Core.Framework;

namespace ACLPlugins.Data.Operations.Utils
{
    /// <summary>
    /// 主键读写门面。托管实体一律走 <see cref="ManagedEntity.GetId"/> / <see cref="ManagedEntity.SetPropertyValue"/>，
    /// 不再编译 CLR 属性委托。
    /// </summary>
    public static class EntityIdHelper
    {
        /// <summary>
        /// CLR 上的 Id 属性（SqlSugar 映射等仍可能需要 PropertyInfo）。
        /// </summary>
        public static PropertyInfo? GetIdProp(Type entityType)
        {
            if (entityType == null) throw new ArgumentNullException(nameof(entityType));
            return entityType.GetProperty(ManagedPropertyRepository.IdentityName);
        }

        public static object? GetIdValue(object entity)
        {
            return entity is ManagedEntity managed ? managed.GetId() : null;
        }

        public static bool IsDefaultIdValue(object? id) => ManagedEntity.IsEmptyKey(id);

        public static void ResetId(object entity)
        {
            if (entity is not ManagedEntity managed)
                return;

            var identity = ManagedPropertyRepository.Instance.GetIdentityProperty(entity.GetType());
            if (identity == null)
                return;

            managed.SetPropertyValue(identity, identity.Coerce(null));
        }
    }
}

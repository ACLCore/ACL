using System;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 用于优雅地声明领域模型实体的自增/非自增主键（解耦底层特定 ORM 特性）。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public class EntityKeyAttribute : Attribute
    {
        /// <summary>
        /// 是否为自增主键 (如 PostgreSQL SERIAL / SQL Server IDENTITY)
        /// </summary>
        public bool IsIdentity { get; set; }

        public EntityKeyAttribute(bool isIdentity = true)
        {
            IsIdentity = isIdentity;
        }
    }
}

using System;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 声明实体的自增或非自增主键，不直接绑定具体 ORM 特性。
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

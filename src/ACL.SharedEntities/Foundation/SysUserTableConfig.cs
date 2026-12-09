using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 用户表格个性化配置持久化实体 (基于 TableId 通用隔离)
    /// 遵循 ACLPlugins 规范：彻底解耦 ORM 特性，仅使用 .NET 原生 DataAnnotations
    /// </summary>
    [Table("SYS_USER_TABLE_CONFIG")]
    public partial class SysUserTableConfig : BaseEntity
    {
        [ManagedProperty(DefaultValue = "admin")]
        [StringLength(32)]
        public partial string UserId { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [StringLength(100)]
        public partial string TableId { get; set; }

        [ManagedProperty(DefaultValue = "{}")]
        [Column(TypeName = "TEXT")]
        public partial string ConfigJson { get; set; }
    }
}

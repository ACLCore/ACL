using ACLPlugins.Data;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 具有指定主键类型的通用审计与软删除实体基类。
    /// 继承自 ManagedEntity，拥有充血模型的所有特性（规则校验、脏跟踪、UI绑定），并支持乐观锁 (IHasETag)。
    /// </summary>
    public abstract partial class BaseEntity<TKey> : ManagedEntity, IHasETag, ISoftDelete
    {
        [Key]
        [Display(Name = "主键")]
        public virtual partial TKey Id { get; set; }

        /// <summary>
        /// 并发控制标签/版本号（数值字符串，从 "1" 开始，每次修改自动 +1）
        /// </summary>
        [ManagedProperty(DefaultValue = "1")]
        public virtual partial string ETag { get; set; }

        public partial DateTime CreatedAt { get; set; }

        [ManagedProperty(DefaultValue = "")]
        public partial string CreatedBy { get; set; }

        public partial DateTime UpdatedAt { get; set; }

        [ManagedProperty(DefaultValue = "")]
        public partial string UpdatedBy { get; set; }

        [ManagedProperty(DefaultValue = false)]
        public partial bool IsDeleted { get; set; }
    }

    /// <summary>
    /// 默认采用 long 类型主键的通用审计与软删除实体基类。
    /// </summary>
    public abstract partial class BaseEntity : BaseEntity<long>
    {
    }
}

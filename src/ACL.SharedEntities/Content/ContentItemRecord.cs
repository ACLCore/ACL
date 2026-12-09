using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 所有内容模型共用的存储行：固定列加扁平 DataJson，唯一键为 (ContentType, Code, OrgId, EnterpriseId)。
    /// 遵循 <see cref="SharedOrgEntity"/> 组织隔离（* 为全局可见），采用物理删除避免占码。
    /// </summary>
    [Table("SYS_CONTENT_ITEM")]
    [HardDelete]
    public partial class ContentItemRecord : SharedOrgEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "内容类型")]
        [NotDuplicate(Group = "Unique", ErrorMessage = "(模型 + 编码 + 组织) 不能重复")]
        public partial string ContentType { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "编码")]
        [NotDuplicate(Group = "Unique")]
        public partial string Code { get; set; }

        [Required]
        [NotDuplicate(Group = "Unique")]
        public override string OrgId { get => base.OrgId; set => base.OrgId = value; }

        [Required]
        [NotDuplicate(Group = "Unique")]
        public override string EnterpriseId { get => base.EnterpriseId; set => base.EnterpriseId = value; }

        [MaxLength(200)]
        [Display(Name = "名称")]
        public partial string? Name { get; set; }

        /// <summary>乐观并发只用 ETag：内容行上必须有值（NOT NULL）。</summary>
        [Required]
        public override string ETag { get => base.ETag; set => base.ETag = value; }

        [ManagedProperty(DefaultValue = "{}")]
        [Required]
        [Column(TypeName = "text")]
        [Display(Name = "JSON")]
        public partial string DataJson { get; set; }
    }
}

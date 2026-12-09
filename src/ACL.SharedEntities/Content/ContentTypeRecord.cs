using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>一张虚拟表的定义。不为此创建物理表。</summary>
    [Table("SYS_CONTENT_TYPE")]
    [HardDelete]
    public partial class ContentTypeRecord : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [NotDuplicate(ErrorMessage = "模型编码不能重复")]
        [Display(Name = "编码")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(200)]
        [Display(Name = "名称")]
        public partial string Name { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(100)]
        [Display(Name = "分组")]
        public partial string GroupCode { get; set; }

        [MaxLength(500)]
        [Display(Name = "说明")]
        public partial string? Description { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "允许新建")]
        public partial bool Creatable { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "出现在列表")]
        public partial bool Listable { get; set; }

        [Display(Name = "系统定义")]
        public partial bool IsSystemDefined { get; set; }

        /// <summary>列上已经有的标记不放这里。这里只留没有单独成列的设置。</summary>
        [ManagedProperty(DefaultValue = "{}")]
        [Required]
        [Column(TypeName = "text")]
        [Display(Name = "其余设置")]
        public partial string SettingsJson { get; set; }
    }
}

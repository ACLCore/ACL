using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>模型分组。可以先建空分组，不依赖下面已经有模型。</summary>
    [Table("SYS_CONTENT_GROUP")]
    [HardDelete]
    public partial class ContentGroupRecord : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [NotDuplicate(ErrorMessage = "分组编码不能重复")]
        [Display(Name = "编码")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(200)]
        [Display(Name = "名称")]
        public partial string Name { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(100)]
        [Display(Name = "上级")]
        public partial string ParentCode { get; set; }

        [Display(Name = "顺序")]
        public partial int Sort { get; set; }
    }
}

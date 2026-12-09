using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>可复用组件。模型自己的列不建组件行。</summary>
    [Table("SYS_CONTENT_PART")]
    [HardDelete]
    public partial class ContentPartRecord : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [NotDuplicate(ErrorMessage = "组件编码不能重复")]
        [Display(Name = "编码")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "{}")]
        [Required]
        [Column(TypeName = "text")]
        [Display(Name = "设置")]
        public partial string SettingsJson { get; set; }
    }
}

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>模型挂上一个组件。挂接名是数据 JSON 里的键。</summary>
    [Table("SYS_CONTENT_TYPE_PART")]
    [HardDelete]
    public partial class ContentTypePartRecord : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [NotDuplicate(Group = "Attach", ErrorMessage = "挂接名不能重复")]
        [Display(Name = "模型")]
        public partial string TypeCode { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [NotDuplicate(Group = "Attach")]
        [Display(Name = "挂接名")]
        public partial string AttachName { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "组件")]
        public partial string PartCode { get; set; }

        [ManagedProperty(DefaultValue = "{}")]
        [Required]
        [Column(TypeName = "text")]
        [Display(Name = "设置")]
        public partial string SettingsJson { get; set; }
    }
}

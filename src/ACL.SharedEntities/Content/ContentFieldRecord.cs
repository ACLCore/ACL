using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>虚拟表的一列。PartCode 为空表示模型自己的列（界面上叫基础模型）。</summary>
    [Table("SYS_CONTENT_FIELD")]
    [HardDelete]
    public partial class ContentFieldRecord : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [MaxLength(100)]
        [NotDuplicate(Group = "Field", ErrorMessage = "字段编码不能重复")]
        [Display(Name = "所属模型")]
        public partial string TypeCode { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(100)]
        [NotDuplicate(Group = "Field")]
        [Display(Name = "所属组件")]
        public partial string PartCode { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [NotDuplicate(Group = "Field")]
        [Display(Name = "字段编码")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(200)]
        [Display(Name = "显示名称")]
        public partial string Name { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "字段类型")]
        public partial string FieldType { get; set; }

        [Display(Name = "必填")]
        public partial bool Required { get; set; }

        [Display(Name = "顺序")]
        public partial int Position { get; set; }

        [Display(Name = "可筛选")]
        public partial bool Filterable { get; set; }

        [Display(Name = "系统定义")]
        public partial bool IsSystemDefined { get; set; }

        /// <summary>显示名、必填、顺序、可筛选、系统定义在列上。这里只留提示、默认值和类型专属设置。</summary>
        [ManagedProperty(DefaultValue = "{}")]
        [Required]
        [Column(TypeName = "text")]
        [Display(Name = "其余设置")]
        public partial string SettingsJson { get; set; }
    }
}

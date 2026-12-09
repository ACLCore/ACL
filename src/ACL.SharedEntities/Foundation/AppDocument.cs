using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 系统文档。站点设置和动态文档存在 SYS_CONTENT_DOCUMENT，一行一个文档。
    /// </summary>
    [Table("SYS_CONTENT_DOCUMENT")]
    public partial class AppDocument : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "模块名称")]
        public partial string ModuleName { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(200)]
        [Display(Name = "程序集名称")]
        public partial string AssemblyName { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "文档类型")]
        [NotDuplicate(Group = "Document", ErrorMessage = "(文档类型 + 文档键) 不能重复")]
        public partial string DocumentType { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "文档标识键")]
        [NotDuplicate(Group = "Document")]
        public partial string DocumentKey { get; set; }

        [ManagedProperty(DefaultValue = "{}")]
        [Required]
        [Column(TypeName = "text")]
        [Display(Name = "JSON")]
        public partial string DataJson { get; set; }
    }
}

using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 层级分类。一条层级分类下挂一棵层级树，供业务级联与层级建模复用。
    /// </summary>
    [Table("SYS_TAXONOMY")]
    public partial class Taxonomy : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(40)]
        [Display(Name = "编码")]
        [NotDuplicate(ErrorMessage = "层级分类编码不能重复")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "名称")]
        public partial string Name { get; set; }

        [MaxLength(500)]
        [Display(Name = "说明")]
        public partial string? Description { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [Display(Name = "层级明细")]
        public partial List<TaxonomyTerm> Terms { get; }
    }
}

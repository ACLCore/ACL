using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Material.Services;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 物料分类。一条物料只挂一个主分类；采购/库存/品质分类由后续业务模块扩展，不在主数据上并行五套树。
    /// </summary>
    [Table("MAT_MITEM_CATEGORY")]
    [BusinessRules(typeof(CategoryTreeRules))]
    public partial class MItemCategory : BaseEntity, ITreeHierarchyEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(40)]
        [Display(Name = "分类编码")]
        [NotDuplicate(ErrorMessage = "分类编码不能重复")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "分类名称")]
        public partial string Name { get; set; }

        [MaxLength(200)]
        [Display(Name = "描述")]
        public partial string? Description { get; set; }

        [Display(Name = "适用形态")]
        public partial MItemType? ItemType { get; set; }

        /// <summary>根节点为 0，对齐 Cascader RootParentValue。</summary>
        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "父级分类")]
        public partial long ParentId { get; set; }

        [ManagedProperty(DefaultValue = 1)]
        [Display(Name = "层级")]
        public partial int Level { get; set; }

        [ManagedProperty(DefaultValue = "/")]
        [MaxLength(250)]
        [Display(Name = "物化路径")]
        public partial string IdPath { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否末级")]
        public partial bool IsLeaf { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }
    }
}

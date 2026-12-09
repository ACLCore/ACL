using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Material.Services;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 物料自定义属性定义。只给人看、给人打，不当查询或计算条件。
    /// </summary>
    [Table("MAT_MITEM_PROP_DEFINE")]
    [BusinessRules(typeof(MItemPropertyDefinitionRules))]
    public partial class MItemPropertyDefinition : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(40)]
        [Display(Name = "属性编码")]
        [NotDuplicate(ErrorMessage = "属性编码不能重复")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(80)]
        [Display(Name = "属性名称")]
        public partial string Name { get; set; }

        [ManagedProperty(DefaultValue = MItemPropertyType.Text)]
        [Required]
        [Display(Name = "值类型")]
        public partial MItemPropertyType PropertyType { get; set; }

        [Display(Name = "适用分类")]
        public partial MItemType? ItemType { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }
    }
}

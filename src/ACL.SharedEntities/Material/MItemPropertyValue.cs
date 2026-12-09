using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Material.Services;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 物料自定义属性值。同一物料同一属性一条。
    /// </summary>
    [Table("MAT_MITEM_PROP_VALUE")]
    [HardDelete]
    [BusinessRules(typeof(MItemPropertyValueRules))]
    public partial class MItemPropertyValue : BaseEntity
    {
        [ParentId]
        [NotDuplicate(Group = "ItemDef", ErrorMessage = "同一物料同一属性只能有一条值")]
        public partial long MItemId { get; set; }

        [RefId]
        [Required]
        [Display(Name = "属性")]
        [NotDuplicate(Group = "ItemDef")]
        public partial long DefinitionId { get; set; }

        public partial MItemPropertyDefinition? Definition { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(200)]
        [Display(Name = "属性值")]
        public partial string Value { get; set; }
    }
}

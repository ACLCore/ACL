using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 供应商与物料关系。物料主数据在 Material 插件；此处存关联与快照字段。
    /// </summary>
    [Table("CSM_SUPPLIER_ITEM")]
    public partial class SupplierMaterial : BaseEntity
    {
        [ParentId]
        [Display(Name = "供应商")]
        public partial long SupplierId { get; set; }

        [RefId]
        [Display(Name = "物料")]
        public partial long? MItemId { get; set; }

        [Required]
        [MaxLength(40)]
        [Display(Name = "物料编码")]
        public partial string Code { get; set; }

        [Required]
        [MaxLength(240)]
        [Display(Name = "物料名称")]
        public partial string Name { get; set; }

        [MaxLength(400)]
        [Display(Name = "描述")]
        public partial string? Description { get; set; }

        [MaxLength(50)]
        [Display(Name = "单位")]
        public partial string? Unit { get; set; }

        [MaxLength(40)]
        [Display(Name = "类型")]
        public partial string? Type { get; set; }
    }
}

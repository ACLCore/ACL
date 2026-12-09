using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>供应商地址。</summary>
    [Table("CSM_SUPPLIER_ADDR")]
    public partial class SupplierAddress : BaseEntity
    {
        [ParentId]
        [Display(Name = "供应商")]
        public partial long SupplierId { get; set; }

        [Required]
        [MaxLength(40)]
        [Display(Name = "地址编码")]
        public partial string AddressCode { get; set; }

        [MaxLength(80)]
        [Display(Name = "国家")]
        public partial string? Country { get; set; }

        [MaxLength(80)]
        [Display(Name = "省份")]
        public partial string? Province { get; set; }

        [MaxLength(80)]
        [Display(Name = "城市")]
        public partial string? City { get; set; }

        [MaxLength(400)]
        [Display(Name = "详细地址")]
        public partial string? DetailAddress { get; set; }

        [MaxLength(80)]
        [Display(Name = "联系人")]
        public partial string? ContactPerson { get; set; }

        [MaxLength(40)]
        [Display(Name = "电话")]
        public partial string? Phone { get; set; }

        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "默认")]
        public partial bool IsDefault { get; set; }
    }
}

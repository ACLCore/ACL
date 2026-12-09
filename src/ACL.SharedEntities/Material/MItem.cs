using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 物料主数据。库存数量、收发料、BOM、默认仓不在本实体。
    /// IsPurchase / IsManufacture 由来源类型派生，供 IQC 等模块读取。
    /// </summary>
    [Table("MAT_MITEM")]
    [BusinessRules(typeof(MItemRules))]
    public partial class MItem : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(40)]
        [Display(Name = "物料编码")]
        [NotDuplicate(ErrorMessage = "物料编码不能重复")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(240)]
        [Display(Name = "物料名称")]
        public partial string Name { get; set; }

        [MaxLength(100)]
        [Display(Name = "物料简称")]
        public partial string? ShortDescription { get; set; }

        [MaxLength(240)]
        [Display(Name = "英文描述")]
        public partial string? EnglishDescription { get; set; }

        [MaxLength(4000)]
        [Display(Name = "描述")]
        public partial string? Description { get; set; }

        [MaxLength(240)]
        [Display(Name = "规格")]
        public partial string? Specification { get; set; }

        [MaxLength(80)]
        [Display(Name = "型号")]
        public partial string? Model { get; set; }

        [MaxLength(40)]
        [Display(Name = "颜色")]
        public partial string? Color { get; set; }

        [MaxLength(240)]
        [Display(Name = "图号")]
        public partial string? DrawingNo { get; set; }

        [MaxLength(40)]
        [Display(Name = "图号版本")]
        public partial string? Version { get; set; }

        [MaxLength(50)]
        [Display(Name = "ERP编码")]
        public partial string? ErpCode { get; set; }

        [MaxLength(80)]
        [Display(Name = "商品条码")]
        public partial string? GoodsBarcode { get; set; }

        [ManagedProperty(DefaultValue = MItemType.Product)]
        [Required]
        [Display(Name = "基本分类")]
        public partial MItemType Type { get; set; }

        [Display(Name = "来源类型")]
        public partial MItemSourceType? ItemSourceType { get; set; }

        [RefId]
        [Display(Name = "物料分类")]
        public partial long? CategoryId { get; set; }

        public partial MItemCategory? Category { get; set; }

        [MaxLength(50)]
        [Display(Name = "采购单位")]
        public partial string? PurchaseUnit { get; set; }

        [ManagedProperty(DefaultValue = 1.0)]
        [Display(Name = "采购换算比")]
        public partial decimal PurchaseUnitRatio { get; set; }

        [ManagedProperty(DefaultValue = "pcs")]
        [Required]
        [MaxLength(50)]
        [Display(Name = "基本单位")]
        public partial string UnitCode { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "单位精度")]
        public partial int Precision { get; set; }

        [Display(Name = "采购件")]
        public partial bool IsPurchase { get; set; }

        [Display(Name = "自制件")]
        public partial bool IsManufacture { get; set; }

        [Display(Name = "虚拟件")]
        public partial bool IsVirtualPart { get; set; }

        [Display(Name = "关键件")]
        public partial bool IsKeyMaterial { get; set; }

        [Display(Name = "最小包装数")]
        public partial decimal? MinPackingQty { get; set; }

        [Display(Name = "采购提前期(天)")]
        public partial int? PurchaseLeadTime { get; set; }

        [Display(Name = "长(CM)")]
        public partial decimal? Length { get; set; }

        [Display(Name = "宽(CM)")]
        public partial decimal? Width { get; set; }

        [Display(Name = "高(CM)")]
        public partial decimal? Height { get; set; }

        [Display(Name = "体积")]
        public partial decimal? Volume { get; set; }

        [Display(Name = "重量")]
        public partial decimal? Weight { get; set; }

        [Display(Name = "来料检验")]
        public partial bool NeedIncomingInspect { get; set; }

        [Display(Name = "需要追溯")]
        public partial bool NeedTracing { get; set; }

        [Display(Name = "批次管理")]
        public partial bool LotControl { get; set; }

        [Display(Name = "保质期(天)")]
        public partial int? ShelfLifeDays { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [MaxLength(500)]
        [Display(Name = "备注")]
        public partial string? Remark { get; set; }

        public partial List<MItemPropertyValue> PropertyValueList { get; }
    }
}

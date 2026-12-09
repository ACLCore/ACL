using ACLPlugins.Core.Framework.Validation;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 视图按钮实体，代表一个页面视图中的操作按钮。
    /// 将来用于权限控制的按钮级配置。
    /// </summary>
    [CatalogManaged]
    [Table("SYS_VIEW_COMMAND")]
    public partial class SysViewCommand : BaseEntity
    {
        // ==========================================
        // 属性注册区
        // ==========================================

        // ==========================================
        // 外键 - 所属页面视图 (N:1 Parent)
        // ==========================================

        [ParentId]
        [Required]
        [Display(Name = "所属页面视图")]
        [NotDuplicate(Group = "PageViewButton")]
        public partial long PageViewId { get; set; }

        // ==========================================
        // 常规属性
        // ==========================================

        /// <summary>
        /// 权限编码，如 CMD.SupplierManager.Supplier.Add
        /// </summary>
        [Required]
        [MaxLength(200)]
        [Display(Name = "权限编码")]
        [NotDuplicate(Group = "PageViewButton", ErrorMessage = "同一视图内权限编码不能重复")]
        public partial string ButtonCode { get; set; }

        [Required]
        [MaxLength(100)]
        [Display(Name = "显示名称")]
        public partial string DisplayName { get; set; }

        [MaxLength(50)]
        [Display(Name = "图标")]
        public partial string? Icon { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [MaxLength(500)]
        [Display(Name = "按钮说明")]
        public partial string? Description { get; set; }

    }
}

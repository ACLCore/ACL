using ACLPlugins.Core.Framework.Validation;
using System.Text.Json.Serialization;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 页面视图实体，代表一个模块下的某个页面/视图。
    /// </summary>
    [CatalogManaged]
    [Table("SYS_PAGE_VIEW")]
    public partial class SysPageView : BaseEntity
    {
        // ==========================================
        // 属性注册区
        // ==========================================

        // ==========================================
        // 外键 - 所属模块 (N:1 Parent)
        // ==========================================

        [ParentId]
        [Required]
        [Display(Name = "所属模块")]
        [NotDuplicate(Group = "ModuleView")]
        public partial long ModuleId { get; set; }

        // ==========================================
        // 常规属性
        // ==========================================

        /// <summary>
        /// 视图编码（实体名，如 Supplier）。
        /// </summary>
        [Required]
        [MaxLength(200)]
        [Display(Name = "视图编码")]
        [NotDuplicate(Group = "ModuleView")]
        public partial string ViewCode { get; set; }

        [Required]
        [MaxLength(100)]
        [Display(Name = "显示名称")]
        public partial string DisplayName { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [MaxLength(500)]
        [Display(Name = "视图说明")]
        public partial string? Description { get; set; }

        /// <summary>
        /// 资源类型：Page（页面）、Part（嵌入部件）、Lookup（选择器，ViewCode 为资源@Code）。Api/Ai 为旧数据，现已改存 SYS_MODULE_API / SYS_MODULE_AI_TOOL，扫描时清掉。
        /// </summary>
        [ManagedProperty(DefaultValue = "Page")]
        [MaxLength(20)]
        [Display(Name = "资源类型")]
        [NotDuplicate(Group = "ModuleView", ErrorMessage = "同一模块内视图编码+资源类型不能重复")]
        public partial string ResourceKind { get; set; }

        // ==========================================
        // 1:N 子列表 - 操作按钮
        // ==========================================

        [Children(Aggregate = false)]
        [JsonIgnore]
        public partial List<SysViewCommand> Buttons { get; }
    }
}

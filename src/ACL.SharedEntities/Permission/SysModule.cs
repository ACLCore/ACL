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
    /// 系统模块实体，代表一个插件/功能模块。
    /// 用于权限管理的模块级配置。
    /// </summary>
    [Table("SYS_MODULE")]
    public partial class SysModule : BaseEntity
    {
        // ==========================================
        // 属性注册区
        // ==========================================

        /// <summary>
        /// 模块编码（程序集名，如 ACLPlugins.SupplierManager）。
        /// </summary>
        [Required]
        [MaxLength(200)]
        [Display(Name = "模块编码")]
        [NotDuplicate(ErrorMessage = "模块编码不能重复")]
        public partial string ModuleCode { get; set; }

        [Required]
        [MaxLength(100)]
        [Display(Name = "显示名称")]
        public partial string DisplayName { get; set; }

        [MaxLength(20)]
        [Display(Name = "平台")]
        public partial string? Platform { get; set; }

        [MaxLength(200)]
        [Display(Name = "标签")]
        public partial string? Tags { get; set; }

        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "是否内置")]
        public partial bool IsBuiltIn { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [MaxLength(500)]
        [Display(Name = "模块说明")]
        public partial string? Description { get; set; }

        // ==========================================
        // 1:N 子列表 - 页面视图
        // ==========================================

        [Children(Aggregate = false)]
        [JsonIgnore]
        public partial List<SysPageView> PageViews { get; }

        // ==========================================
        // 1:N 子列表 - API 端点 / AI 工具（扫描从服务路由表同步）
        // 只能由扫描写入：用 RegisterNavigationList，保存模块时不会按提交内容增删改这两张表，
        // 否则有模块保存权限的人能伪造一条接口/AI 工具（例如权限码 *），授权页会照表展示。
        // ==========================================

        [Children(Aggregate = false)]
        [JsonIgnore]
        public partial List<SysModuleApi> Apis { get; }

        [Children(Aggregate = false)]
        [JsonIgnore]
        public partial List<SysModuleAiTool> AiTools { get; }
    }
}

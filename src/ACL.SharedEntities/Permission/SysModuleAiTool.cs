using ACLPlugins.Core.Framework.Validation;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 模块下的 AI 工具，由扫描从服务路由表同步，只读。
    /// </summary>
    [CatalogManaged]
    [Table("SYS_MODULE_AI_TOOL")]
    public partial class SysModuleAiTool : BaseEntity
    {
        [ParentId]
        [Required]
        [Display(Name = "所属模块")]
        public partial long ModuleId { get; set; }

        /// <summary>AiToolName，全局唯一；代码侧按 OrdinalIgnoreCase 匹配。</summary>
        [Required]
        [MaxLength(100)]
        [Display(Name = "工具名")]
        [NotDuplicate(ErrorMessage = "AI 工具名不能重复")]
        public partial string ToolName { get; set; }

        [MaxLength(1000)]
        [Display(Name = "工具说明")]
        public partial string? ToolDescription { get; set; }

        [MaxLength(100)]
        [Display(Name = "提示标题")]
        public partial string? PromptTitle { get; set; }

        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "执行前确认")]
        public partial bool ConfirmBeforeExecute { get; set; }

        [MaxLength(100)]
        [Display(Name = "服务名")]
        public partial string ServiceName { get; set; }

        [MaxLength(100)]
        [Display(Name = "方法名")]
        public partial string MethodName { get; set; }

        [MaxLength(10)]
        [Display(Name = "HTTP 方法")]
        public partial string HttpMethod { get; set; }

        [MaxLength(300)]
        [Display(Name = "路径")]
        public partial string FullPath { get; set; }

        /// <summary>原样复制 ApiFunctionInfo.Permission，不重新计算。</summary>
        [Required]
        [MaxLength(200)]
        [Display(Name = "权限编码")]
        public partial string PermissionCode { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }
    }
}

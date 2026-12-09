using ACLPlugins.Core.Framework.Validation;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 模块下的 API 端点，由扫描从服务路由表同步，只读。
    /// </summary>
    [CatalogManaged]
    [Table("SYS_MODULE_API")]
    public partial class SysModuleApi : BaseEntity
    {
        [ParentId]
        [Required]
        [Display(Name = "所属模块")]
        [NotDuplicate(Group = "ModuleApi")]
        public partial long ModuleId { get; set; }

        /// <summary>ApiFunctionInfo.ServiceName</summary>
        [Required]
        [MaxLength(100)]
        [Display(Name = "服务名")]
        public partial string ServiceName { get; set; }

        [Required]
        [MaxLength(100)]
        [Display(Name = "方法名")]
        public partial string MethodName { get; set; }

        [Required]
        [MaxLength(10)]
        [Display(Name = "HTTP 方法")]
        [NotDuplicate(Group = "ModuleApi", ErrorMessage = "同一模块内路径+HTTP 方法不能重复")]
        public partial string HttpMethod { get; set; }

        [Required]
        [MaxLength(300)]
        [Display(Name = "路径")]
        [NotDuplicate(Group = "ModuleApi")]
        public partial string FullPath { get; set; }

        [MaxLength(500)]
        [Display(Name = "说明")]
        public partial string? Description { get; set; }

        [MaxLength(200)]
        [Display(Name = "服务说明")]
        public partial string? ServiceDescription { get; set; }

        /// <summary>Anonymous（匿名）、LoginOnly（仅需登录）或 Permission（需权限码）。</summary>
        [ManagedProperty(DefaultValue = "Permission")]
        [MaxLength(20)]
        [Display(Name = "鉴权方式")]
        public partial string AuthMode { get; set; }

        /// <summary>原样复制 ApiFunctionInfo.Permission，不重新计算。</summary>
        [MaxLength(200)]
        [Display(Name = "权限编码")]
        public partial string? PermissionCode { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }
    }
}

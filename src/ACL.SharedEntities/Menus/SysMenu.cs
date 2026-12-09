using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 侧栏菜单项（一行一个节点；由 Core.Menus 自建表维护）。
    /// </summary>
    [Table("SYS_MENU")]
    public partial class SysMenu : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [MaxLength(100)]
        [Display(Name = "编码")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "标题")]
        public partial string Title { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(100)]
        [Display(Name = "显示名")]
        public partial string DisplayName { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(500)]
        [Display(Name = "描述")]
        public partial string Description { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(500)]
        [Display(Name = "路由路径")]
        public partial string Path { get; set; }

        [ManagedProperty(DefaultValue = "fluent:folder-24-regular")]
        [MaxLength(100)]
        [Display(Name = "图标")]
        public partial string IconClass { get; set; }

        [ManagedProperty(DefaultValue = 0L)]
        [Display(Name = "父节点Id")]
        public partial long ParentId { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "系统内置")]
        public partial bool IsSystem { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "默认展开")]
        public partial bool Expanded { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(200)]
        [Display(Name = "权限码")]
        public partial string PermissionCode { get; set; }
    }
}

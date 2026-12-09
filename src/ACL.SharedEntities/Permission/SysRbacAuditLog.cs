using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;

namespace ACL.SharedEntities
{
    public enum RbacAuditChangeType
    {
        [Display(Name = "角色权限码")]
        RolePermission = 1,

        [Display(Name = "用户组角色")]
        GroupRole = 2,

        [Display(Name = "用户组成员")]
        GroupMember = 3,

        [Display(Name = "组织成员")]
        UserOrg = 4,

        [Display(Name = "组织管理员")]
        OrgAdmin = 5,

        [Display(Name = "用户组组长")]
        GroupOwner = 6,

        [Display(Name = "组织角色与数据范围")]
        UserOrgAuthorization = 7,

        [Display(Name = "用户组数据范围")]
        GroupScope = 8
    }

    public enum RbacAuditOperation
    {
        [Display(Name = "新增")]
        Added = 1,

        [Display(Name = "移除")]
        Removed = 2,

        [Display(Name = "修改")]
        Changed = 3
    }

    /// <summary>
    /// 授权变更审计日志（只追加、禁止修改或删除），每行记录一条原子变更（如角色权限、用户组/组织成员）。
    /// 同一次保存产生的记录共用 <see cref="BatchId"/>。
    /// </summary>
    [Table("SYS_RBAC_AUDIT_LOG")]
    [BusinessRules(typeof(SysRbacAuditLogRules))]
    public partial class SysRbacAuditLog : BaseEntity
    {
        [Display(Name = "批次")]
        public partial long BatchId { get; set; }

        [Required]
        [Display(Name = "变更类型")]
        public partial RbacAuditChangeType ChangeType { get; set; }

        [Required]
        [Display(Name = "操作")]
        public partial RbacAuditOperation Operation { get; set; }

        [Display(Name = "对象 ID")]
        public partial long TargetId { get; set; }

        /// <summary>写入时的角色编码 / 用户组编码快照。</summary>
        [MaxLength(100)]
        [Display(Name = "对象编码")]
        public partial string? TargetCode { get; set; }

        /// <summary>写入时的角色名称 / 用户组名称快照。早于该列的历史行为空，查询时按 Id 补齐显示。</summary>
        [MaxLength(200)]
        [Display(Name = "对象")]
        public partial string? TargetName { get; set; }

        /// <summary>角色 ID（GroupRole）或用户 ID（GroupMember）；RolePermission 为空。</summary>
        [Display(Name = "变更项 ID")]
        public partial long? SubjectId { get; set; }

        /// <summary>权限码 / 角色编码 / 用户账号快照。</summary>
        [Required]
        [MaxLength(200)]
        [Display(Name = "变更项")]
        public partial string SubjectCode { get; set; }

        /// <summary>写入时的角色名称 / 用户姓名 / 权限名称快照。权限码对不上目录时仍是编码。历史行为空时查询补齐。</summary>
        [MaxLength(200)]
        [Display(Name = "变更项名称")]
        public partial string? SubjectName { get; set; }

        [MaxLength(100)]
        [Display(Name = "操作人")]
        public partial string OperatorId { get; set; }

        [MaxLength(100)]
        [Display(Name = "操作人姓名")]
        public partial string? OperatorName { get; set; }

        /// <summary>变更时间（UTC）。</summary>
        [Display(Name = "变更时间")]
        public partial DateTime OccurredAt { get; set; }
    }

    public static class SysRbacAuditLogRules
    {
        public static Task OnSavingAsync(SysRbacAuditLog entity, DataAction action, IServiceProvider sp)
        {
            ACLPlugins.Data.ReadOnlyTable.GuardSystemMaintained(action, "授权变更审计只能由系统追加");
            return Task.CompletedTask;
        }
    }
}

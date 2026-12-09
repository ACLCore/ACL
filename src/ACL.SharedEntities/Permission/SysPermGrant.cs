using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 角色-权限授予。存储字符串权限码（菜单动作或独立 API），不是按钮外键。
    /// </summary>
    [Table("SYS_PERM_GRANT")]
    [BusinessRules(typeof(SysPermGrantRules))]
    public partial class SysPermGrant : BaseEntity
    {
        [ParentId]
        [Required]
        [Display(Name = "所属角色")]
        public partial long RoleId { get; set; }

        public partial SysRole? Role { get; set; }

        /// <summary>
        /// 权限编码（页面动作 / 独立 API / 助手工具）。页面动作为 CMD.，独立接口为 API.，助手工具为 AI.。后面都是 {Module}.{Resource}.{Action}。
        /// </summary>
        [Required]
        [MaxLength(200)]
        [Display(Name = "权限编码")]
        public partial string PermissionCode { get; set; }

        // 虚拟列：不入库。CMD.、API. 或 AI. 开头，动作是最后一段，资源是倒数第二段，其余是模块。

        [Computed]
        [Display(Name = "模块")]
        public string ModuleTitle => Part(PermissionCode, 0);

        [Computed]
        [Display(Name = "页面 / 接口")]
        public string ResourceTitle => Part(PermissionCode, 1);

        [Computed]
        [Display(Name = "操作")]
        public string ActionTitle => Part(PermissionCode, 2);

        // 角色页树形列表用。不入库、不进 JSON 的暂存；对外只出下面三个虚拟列。

        [NotMapped]
        public long TreeParentIdValue { get; set; }

        [NotMapped]
        public string? TitleText { get; set; }

        [NotMapped]
        public string? KindText { get; set; }

        /// <summary>树父级。0 表示模块根。分组行是负数 Id，真实授权行挂在页面节点下。</summary>
        [Computed]
        public long TreeParentId => TreeParentIdValue;

        [Computed]
        [Display(Name = "名称")]
        public string NodeTitle => string.IsNullOrWhiteSpace(TitleText)
                    ? (string.IsNullOrWhiteSpace(ActionTitle) ? PermissionCode ?? string.Empty : ActionTitle)
                    : TitleText!;

        [Computed]
        [Display(Name = "类型")]
        public string NodeKind => KindText ?? string.Empty;

        private static string Part(string? permissionCode, int index)
        {
            if (string.IsNullOrWhiteSpace(permissionCode)) return string.Empty;
            var code = permissionCode.Trim();
            string rest;
            if (code.StartsWith("AI.", StringComparison.Ordinal))
                rest = code["AI.".Length..];
            else if (code.StartsWith("API.", StringComparison.Ordinal))
                rest = code["API.".Length..];
            else if (code.StartsWith("CMD.", StringComparison.Ordinal))
                rest = code["CMD.".Length..];
            else
                return string.Empty;
            var lastDot = rest.LastIndexOf('.');
            if (lastDot <= 0 || lastDot >= rest.Length - 1) return string.Empty;
            var action = rest[(lastDot + 1)..];
            var head = rest[..lastDot];
            var resourceDot = head.LastIndexOf('.');
            if (resourceDot <= 0 || resourceDot >= head.Length - 1) return string.Empty;

            return index switch
            {
                0 => head[..resourceDot],
                1 => head[(resourceDot + 1)..],
                _ => action
            };
        }
    }

    /// <summary>逐条维护授权时同 <see cref="SysRoleRules.EnsureCanGrantAsync"/>：不能动管理员角色，不能授出自己没有的权限。</summary>
    public static class SysPermGrantRules
    {
        public static void ValidateDirectPermission(string code)
        {
            if (code?.Trim().StartsWith(PermissionCodes.LookupPrefix, StringComparison.Ordinal) == true)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("数据源权限由业务绑定自动推导，不能单独授权。");
        }

        public static async Task OnSavingAsync(SysPermGrant entity, DataAction action, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var current = sp.GetService<ICurrentUserService>();

            if (action is DataAction.Insert or DataAction.Copy)
            {
                ValidateDirectPermission(entity.PermissionCode);
                await SysRoleRules.EnsureCanGrantAsync(current, db, entity.RoleId, new[] { entity.PermissionCode });
                return;
            }

            if (action is not (DataAction.Update or DataAction.Delete)) return;
            var stored = await db.Queryable<SysPermGrant>().InSingleAsync(entity.Id);
            if (stored == null) return;
            if (action == DataAction.Delete)
            {
                await SysRoleRules.EnsureCanGrantAsync(current, db, stored.RoleId, Array.Empty<string>());
                return;
            }

            var roleId = DirtyValue.Pick(entity, nameof(SysPermGrant.RoleId), entity.RoleId, stored.RoleId);
            var code = DirtyValue.Pick(entity, nameof(SysPermGrant.PermissionCode), entity.PermissionCode, stored.PermissionCode);
            ValidateDirectPermission(code);
            if (roleId == stored.RoleId && string.Equals(code, stored.PermissionCode, StringComparison.Ordinal)) return;
            await SysRoleRules.EnsureCanGrantAsync(current, db, stored.RoleId, Array.Empty<string>());
            await SysRoleRules.EnsureCanGrantAsync(current, db, roleId, new[] { code });
        }
    }
}

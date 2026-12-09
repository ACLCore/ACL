using System.Text.Json.Serialization;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.Pipeline;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 系统用户。可绑定多个角色与多个组织。
    /// </summary>
    [Table("SYS_USER")]
    [BusinessRules(typeof(SysUserRules))]
    public partial class SysUser : BaseEntity, ACLPlugins.Abstractions.Security.IUser
    {
        // ==========================================
        // 属性注册区
        // ==========================================

        /// <summary>
        /// 用户登录账号/编码（如 admin, zhangsan）。
        /// </summary>
        [Required]
        [MaxLength(100)]
        [Display(Name = "用户账号")]
        [NotDuplicate(ErrorMessage = "用户账号不能重复")]
        public partial string UserCode { get; set; }

        /// <summary>
        /// 用户姓名/显示昵称。
        /// </summary>
        [Required]
        [MaxLength(100)]
        [Display(Name = "用户姓名")]
        public partial string UserName { get; set; }

        /// <summary>
        /// 密码哈希值。只读出库不序列化到前端，写入仍接受（用于新建时提交明文再哈希）。
        /// </summary>
        [MaxLength(200)]
        [Display(Name = "密码哈希")]
        [Password]
        [JsonConverter(typeof(ACLPlugins.Abstractions.Json.SecretStringJsonConverter))]
        public partial string? PasswordHash { get; set; }

        [MaxLength(100)]
        [Display(Name = "电子邮箱")]
        [Email]
        public partial string? Email { get; set; }

        [MaxLength(50)]
        [Display(Name = "联系电话")]
        public partial string? Phone { get; set; }

        /// <summary>
        /// 是否超级管理员（超级管理员直接拥有所有权限）。
        /// </summary>
        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "是否超级管理员")]
        public partial bool IsAdmin { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [MaxLength(500)]
        [Display(Name = "用户备注")]
        public partial string? Description { get; set; }

        // ==========================================
        // 安全戳与生命周期治理属性
        // ==========================================

        /// <summary>
        /// 安全戳（每次修改密码、账号到期、重置权限或管理员强制踢下线时自动刷新，导致所有已签发的旧 Token 瞬间失效）。
        /// </summary>
        [MaxLength(100)]
        [Display(Name = "安全戳")]
        [JsonConverter(typeof(ACLPlugins.Abstractions.Json.SecretStringJsonConverter))]
        public partial string? SecurityStamp { get; set; }

        /// <summary>
        /// 账号强制到期时间（到达该时间后账号自动被系统拦截拒绝登录与业务访问）。
        /// </summary>
        [Display(Name = "账号有效期截止")]
        public partial DateTime? ExpireTime { get; set; }

        /// <summary>
        /// 账号锁定截止时间（连续输错密码过多时触发）。
        /// </summary>
        [Display(Name = "锁定截止时间")]
        public partial DateTime? LockoutUntil { get; set; }

        /// <summary>当前账号是否仍处于登录锁定状态。</summary>
        [Computed]
        [Display(Name = "锁定状态")]
        public bool IsLocked => LockoutUntil.HasValue && LockoutUntil.Value > DateTime.UtcNow;

        /// <summary>
        /// 连续登录失败次数计数。
        /// </summary>
        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "连续登录失败次数")]
        public partial int AccessFailedCount { get; set; }

        /// <summary>
        /// 最近一次设置密码的时间（UTC）。密码有效期从这里算；为空时按创建时间算。
        /// </summary>
        [Display(Name = "密码修改时间")]
        public partial DateTime? PasswordChangedAt { get; set; }

        /// <summary>
        /// 下次登录必须修改密码。管理员重置密码时可勾上；本人改完密码后自动清除。
        /// 登录校验通过密码后若为 true，拒绝签发 Token 并返回 PASSWORD_MUST_CHANGE，由登录页引导改密。
        /// </summary>
        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "下次登录必须修改密码")]
        public partial bool MustChangePassword { get; set; }

        // ==========================================
        // 1:N 子列表 - 用户所属角色关联
        // ==========================================

        [JsonIgnore]
        public partial List<SysUserOrg> UserOrgs { get; }

        [JsonIgnore]
        [Display(Name = "所属角色")]
        public partial List<SysUserOrgRole> UserRoles { get; }
    }

    /// <summary>
    /// 组织管理员只能管自己组织及下级组织里的人。新建用户的范围检查放在整单之后，那时子表"所属组织"才落库。
    /// 密码哈希、改密历史由用户模块的保存中间件处理，不在这里。
    /// </summary>
    public static class SysUserRules
    {
        public static async Task OnSavingAsync(SysUser entity, DataAction action, IServiceProvider sp)
        {
            var guard = Guard(sp);
            if (action is DataAction.Insert or DataAction.Copy) return;

            if (action == DataAction.Delete)
            {
                if (guard != null) await guard.EnsureCanManageUserAsync(entity.Id);
                return;
            }

            if (action != DataAction.Update) return;

            // 只改了子表（所属组织/角色）时不查主表权限，由子表各自的检查把关
            var dirty = entity.GetDirtyProperties().Select(p => p.Name).ToList();
            if (dirty.Count == 0) return;
            if (guard != null) await guard.EnsureCanManageUserAsync(entity.Id);
            // 表单会把 IsAdmin 原值也带回来并标脏，所以和库里的值比，真的改了才拦
            if (!dirty.Contains(nameof(SysUser.IsAdmin)) || !await IsAdminChangedAsync(entity, sp)) return;
            if (guard != null && await guard.GetManagedOrgCodesAsync() != null)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有全局管理员能设置或取消全局管理员。");
            if (!entity.IsAdmin) await RevokeAdminSessionsAsync(entity, sp);
        }

        /// <summary>
        /// 取消全局管理员：旧令牌里的 IsAdmin 声明仍是 true，轮换安全戳让它失效；
        /// 权限缓存里的 * 也要清，否则重新登录后缓存期内仍按管理员放行。缓存按 Id 和账号两种键存。
        /// </summary>
        private static async Task RevokeAdminSessionsAsync(SysUser entity, IServiceProvider sp)
        {
            entity.SecurityStamp = Guid.NewGuid().ToString("N");
            if (sp.GetService<ICurrentUserService>() is not ICurrentUserService current) return;
            current.InvalidatePermissions(entity.Id.ToString());
            var code = await sp.GetRequiredService<ISqlSugarClient>().Queryable<SysUser>()
                .Where(u => u.Id == entity.Id).Select(u => u.UserCode).FirstAsync();
            if (!string.IsNullOrWhiteSpace(code)) current.InvalidatePermissions(code);
        }

        /// <summary>
        /// 主表和子表都写完、事务还没提交：新建用户的所属组织必须都在操作人范围内（组织管理员至少要选一个）；
        /// 只有一个所属组织时自动设为默认；多个组织时必须且只能有一个默认组织。
        /// </summary>
        public static async Task OnAggregateSavedAsync(SysUser entity, DataAction action, IServiceProvider sp)
        {
            if (action is not (DataAction.Insert or DataAction.Copy or DataAction.Update)) return;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var orgs = await db.Queryable<SysUserOrg>()
                .Where(o => o.UserId == entity.Id && o.IsDeleted == false)
                .ToListAsync();

            if (action is DataAction.Insert or DataAction.Copy)
            {
                var guard = Guard(sp);
                if (guard != null)
                    await guard.EnsureCanCreateUserAsync(
                        orgs.Select(o => (o.OrgId ?? "").Trim()).Where(c => c.Length > 0).Distinct().ToList(),
                        entity.IsAdmin);
            }

            // 以主子表保存后的最终结果判断：包含新增、取消默认以及删除到只剩一个组织。
            if (orgs.Count == 1 && !orgs[0].IsDefault)
            {
                var membershipId = orgs[0].Id;
                await db.Updateable<SysUserOrg>()
                    .SetColumns(o => o.IsDefault == true)
                    .Where(o => o.Id == membershipId && o.UserId == entity.Id && !o.IsDeleted)
                    .ExecuteCommandAsync();
                orgs[0].IsDefault = true;
                // 保存结果会直接返回主表，已装载的子表也应反映自动补齐的默认标记。
                if (entity.HasLoadedProperty(SysUser.UserOrgsProperty))
                    foreach (var row in entity.UserOrgs.Where(o => o.Id == membershipId))
                        row.IsDefault = true;
            }

            if (orgs.Count > 1 && orgs.Count(o => o.IsDefault) != 1)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("所属组织里必须且只能有一个默认组织。");
        }

        /// <summary>取守卫；取不到且当前用户是全局管理员时返回 null（不受限），否则抛异常。</summary>
        public static IOrgMembershipGuard? Guard(IServiceProvider sp)
            => OrgMembershipGuards.Require(sp.GetService<IOrgMembershipGuard>(), sp.GetService<ICurrentUserService>());

        /// <summary>同一次保存里刚新建的用户还没有所属组织，子表行不按"能否管这个人"检查，由整单检查把关。</summary>
        public static Task EnsureCanManageAsync(IOrgMembershipGuard guard, IServiceProvider sp, long userId)
            => userId > 0 && !SaveScope.IsNew(sp, userId) ? guard.EnsureCanManageUserAsync(userId) : Task.CompletedTask;

        private static async Task<bool> IsAdminChangedAsync(SysUser entity, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var stored = await db.Queryable<SysUser>().Where(u => u.Id == entity.Id).Select(u => u.IsAdmin).FirstAsync();
            return stored != entity.IsAdmin;
        }
    }
}


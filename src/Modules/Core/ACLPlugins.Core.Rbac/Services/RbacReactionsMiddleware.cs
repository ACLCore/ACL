using ACLPlugins.Security;
using System;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 授权数据写入后的反应：审计、权限缓存失效、踢会话。规则（能不能写）在实体上，这里只做写完之后的事。
    /// 按实体名匹配、按属性名取值：软链接进别的插件的同名实体不是这里的 CLR 类型。
    /// </summary>
    public sealed class RbacReactionsMiddleware : ISaveMiddleware
    {
        public async Task InvokeAsync(SaveContext context, SaveDelegate next)
        {
            var sp = context.ServiceProvider;
            switch (context.EntityType.Name)
            {
                case nameof(SysPermGrant):
                    await PermGrantAsync(context, next, sp);
                    return;
                case nameof(SysOrg):
                    await OrgAsync(context, next, sp);
                    return;
                case nameof(SysUserGroupScope):
                    var groupId = DirtyValue.Get<long>(context.Entity, nameof(SysUserGroupScope.GroupId));
                    if (context.Action is DataAction.Update or DataAction.Delete)
                    {
                        var scopeId = DirtyValue.Get<long>(context.Entity, nameof(SysUserGroupScope.Id));
                        groupId = await sp.GetRequiredService<ISqlSugarClient>().Queryable<SysUserGroupScope>().Where(x => x.Id == scopeId).Select(x => x.GroupId).FirstAsync();
                    }
                    await next(context);
                    await Cache(sp).InvalidateGroupMembersAsync(groupId);
                    return;
                case nameof(SysUserGroup):
                    await next(context);
                    // 启用状态或组织变化都会改变成员的有效角色；按组全量失效
                    if (context.Action == DataAction.Update)
                    {
                        await Cache(sp).InvalidateGroupMembersAsync(DirtyValue.Get<long>(context.Entity, nameof(SysUserGroup.Id)));
                        await AuditGroupScopeAsync(context, DirtyValue.Get<long>(context.Entity, nameof(SysUserGroup.Id)), sp);
                    }
                    return;
                case nameof(SysRole):
                    await next(context);
                    // 启停、管理员标记、组织范围或删除会影响持有该角色的所有人
                    if (context.Action is DataAction.Update or DataAction.Delete)
                        Cache(sp).InvalidateAll();
                    return;
                case nameof(SysRoleOrg):
                    await next(context);
                    Cache(sp).InvalidateAll();
                    return;
                default:
                    await next(context);
                    return;
            }
        }

        private static async Task PermGrantAsync(SaveContext context, SaveDelegate next, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var id = DirtyValue.Get<long>(context.Entity, nameof(SysPermGrant.Id));
            var stored = context.Action is DataAction.Update or DataAction.Delete
                ? await db.Queryable<SysPermGrant>().InSingleAsync(id)
                : null;

            await next(context);

            var audit = Audit(sp);
            var entity = (ManagedEntity)context.Entity;
            var roleId = DirtyValue.Get<long>(entity, nameof(SysPermGrant.RoleId));
            var code = DirtyValue.Get<string>(entity, nameof(SysPermGrant.PermissionCode)) ?? string.Empty;

            if (context.Action is DataAction.Insert or DataAction.Copy)
            {
                await audit.RecordRolePermissionsAsync(roleId, new[] { code }, Array.Empty<string>());
            }
            else if (stored != null && context.Action == DataAction.Delete)
            {
                await audit.RecordRolePermissionsAsync(stored.RoleId, Array.Empty<string>(), new[] { stored.PermissionCode });
            }
            else if (stored != null)
            {
                roleId = DirtyValue.Pick(entity, nameof(SysPermGrant.RoleId), roleId, stored.RoleId);
                code = DirtyValue.Pick(entity, nameof(SysPermGrant.PermissionCode), code, stored.PermissionCode);
                if (roleId == stored.RoleId && string.Equals(code, stored.PermissionCode, StringComparison.Ordinal)) return;
                await audit.RecordRolePermissionsAsync(stored.RoleId, Array.Empty<string>(), new[] { stored.PermissionCode });
                await audit.RecordRolePermissionsAsync(roleId, new[] { code }, Array.Empty<string>());
            }

            Cache(sp).InvalidateAll();
        }

        // 登录边界调整或组织停用后重新计算权限，并撤销受影响成员的旧会话。
        private static async Task OrgAsync(SaveContext context, SaveDelegate next, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var entity = (ManagedEntity)context.Entity;
            SysOrg? stored = null;
            if (context.Action == DataAction.Update)
                stored = await db.Queryable<SysOrg>().InSingleAsync(DirtyValue.Get<long>(entity, nameof(SysOrg.Id)));

            await next(context);

            if (stored == null) return;
            var enabled = DirtyValue.Pick(entity, nameof(SysOrg.IsEnabled), DirtyValue.Get<bool>(entity, nameof(SysOrg.IsEnabled)), stored.IsEnabled);
            var loginOrg = DirtyValue.Pick(entity, nameof(SysOrg.IsLoginOrg), DirtyValue.Get<bool>(entity, nameof(SysOrg.IsLoginOrg)), stored.IsLoginOrg);
            var boundaryChanged = loginOrg != stored.IsLoginOrg;
            if (!boundaryChanged && !(stored.IsEnabled && !enabled)) return;
            // 新边界也影响上级组织的节点范围，不能只清本组织成员缓存。
            Cache(sp).InvalidateAll();

            var members = await OrgSessionKicker.MembersOfSubtreeAsync(db, stored.OrgCode);
            await OrgSessionKicker.KickUsersAsync(db, Cache(sp), members, sp.GetService<IUserService>());
        }

        private static async Task AuditGroupScopeAsync(SaveContext context, long groupId, IServiceProvider sp)
        {
            var current = sp.GetService<ICurrentUserService>();
            await sp.GetRequiredService<ISqlSugarClient>().Insertable(new SysRbacAuditLog {
                Id = EntityRuntime.NextLongId(), BatchId = EntityRuntime.NextLongId(),
                ChangeType = RbacAuditChangeType.GroupScope, Operation = RbacAuditOperation.Changed,
                TargetId = groupId, TargetName = "用户组数据范围", SubjectCode = context.Action.ToString(),
                OperatorId = current?.UserId ?? "system", OccurredAt = DateTime.UtcNow
            }).ExecuteCommandAsync();
        }

        private static IRbacAuditWriter Audit(IServiceProvider sp) => sp.GetRequiredService<IRbacAuditWriter>();

        private static IPermissionCacheInvalidator Cache(IServiceProvider sp) => sp.GetRequiredService<IPermissionCacheInvalidator>();
    }
}

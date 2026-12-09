using ACL.SharedEntities;
using ACLPlugins.Abstractions;
using ACLPlugins.Commands;
using ACLPlugins.Core;
using ACLPlugins.Core.Rbac.Commands;
using ACLPlugins.Core.Rbac.Models;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// RBAC 核心权限模块启动与服务注册类。
    /// 遵循 ACLPlugins Core 插件规范，在 DI 中注册 RbacAppResources。
    /// </summary>
    public class RbacModule : ModuleStartup
    {
        public override int Order => 2; // 核心层 (Foundation: 1, Rbac: 2)

        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAppResourceProvider, RbacAppResources>();
            AddMenuRegistrar<RbacMenuRegistrar>(services);
            services.AddScoped<ICurrentUserService, CurrentUserService>();
            services.AddScoped<IRolePermissionAppService, RolePermissionAppService>();
            services.AddScoped<ICommandDialogHost, RbacCommandDialogHost>();
            services.AddCommandHandler<GrantPermissionsHandler>();
            services.AddCommandHandler<AddGroupMembersHandler>();
            services.AddCommandHandler<AddGroupScopesHandler>();

            services.AddScoped<ACLPlugins.Data.Security.IEntityRowFilterByName, GroupAuthorizationRowFilter>();
            services.AddCommandHandler<AssignGroupRolesHandler>();
            services.AddCommandHandler<AddRoleUsersHandler>();
            services.AddCommandHandler<AddUserRolesHandler>();

            services.AddScoped<ACLPlugins.Data.Security.IEntityRowFilterByName, RoleRowFilter>();
            services.AddCommandHandler<SetGroupOwnerHandler>();
            services.AddCommandHandler<UnsetGroupOwnerHandler>();






            // 封闭泛型优先于开放泛型 IRepository<>：审计行对所有调用方（含数据网关）只能追加
            services.AddScoped<IRepository<SysRbacAuditLog>, AppendOnlyRepository<SysRbacAuditLog>>();
            services.AddScoped<IRbacAuditWriter, RbacAuditWriter>();
            services.AddScoped<IPermissionCacheInvalidator, PermissionCacheInvalidator>();
            services.AddScoped<IUserGroupAppService, UserGroupAppService>();
            // 用户模块从「用户 → 所属组」一侧加组时复用这里的校验、审计与缓存失效
            services.AddScoped<IUserGroupMembership, UserGroupMembershipAdapter>();
            services.AddScoped<IOrgMembershipGuard, OrgMembershipGuard>();
            // 选人范围：角色成员 / 用户组成员 Lookup 与保存共用（对齐 UserAdminRowFilter）
            services.AddScoped<IUserPickScope, UserPickScope>();
            services.AddScoped<ACLPlugins.Data.Operations.Pipeline.ISaveMiddleware, RbacReactionsMiddleware>();
            // 用户和用户关联表的行范围，框架在所有数据入口统一套用
            services.AddScoped<ACLPlugins.Data.Security.IEntityRowFilterByName, UserAdminRowFilter>();
            services.AddScoped<ACLPlugins.Data.Security.IEntityRowFilterByName, OrganizationRowFilter>();
            services.AddScoped<IEffectiveAccessService, EffectiveAccessService>();
            services.AddScoped<IOrganizationDataScope, OrganizationDataScope>();
            services.AddScoped<ACLPlugins.Data.Security.IEntityRowFilterByName, UserOrgAuthorizationRowFilter>();
        }

        public override void Configure(IServiceProvider serviceProvider)
        {
            InitTablesIfEnabled(serviceProvider,
                typeof(SysUser),
                typeof(SysRole),
                typeof(SysRoleOrg),
                typeof(SysUserOrg),
                typeof(SysUserOrgRole),
                typeof(SysUserOrgScope),
                typeof(SysOrg),
                typeof(SysPermGrant),
                typeof(SysUserGroup),
                typeof(SysUserGroupMember),
                typeof(SysUserGroupRole),
                typeof(SysUserGroupScope),
                typeof(SysRbacAuditLog)
            );
        }
    }
}

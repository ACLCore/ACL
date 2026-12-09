using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Reflection;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.Services;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Tests
{
    /// <summary>
    /// 每个用例一个独立 SQLite 库。<see cref="Services"/> 与 <see cref="CreateHostServices"/> 都带 Rbac 插件注册，
    /// 后者对应 EntityCrud 命令通道拿到的复合容器。
    /// </summary>
    public abstract class RbacTestBase : IDisposable
    {
        protected const string Operator = "op_admin";
        protected const string ViewA = "CMD.Test.DocA.View";
        protected const string AddA = "CMD.Test.DocA.Add";
        protected const string ViewB = "CMD.Test.DocB.View";

        private readonly string _dbPath;
        private readonly TimeSpan _originalGuardWindow;

        protected RbacTestBase()
        {
            _dbPath = Path.Combine(Path.GetTempPath(), $"rbac_{Guid.NewGuid():N}.sqlite");
            Db = new SqlSugarClient(ACLPlugins.Data.ConnectionConfigFactory.Create(
                "DefaultConnection", AclTestDb.Conn($"DataSource={_dbPath}"), AclTestDb.Kind));
            Db.QueryFilter.AddTableFilter<ISoftDelete>(it => it.IsDeleted == false);
            new SqlSugarDbContext(Db).InitTables(
                typeof(SysModule),
                typeof(SysUser),
                typeof(SysRole),
                typeof(SysRoleOrg),
                typeof(SysUserOrg),
                typeof(SysUserOrgRole),
                typeof(SysUserOrgScope),
                typeof(SysUserGroupScope),
                typeof(SysOrg),
                typeof(SysPermGrant),
                typeof(SysUserGroup),
                typeof(SysUserGroupMember),
                typeof(SysUserGroupRole),
                typeof(SysRbacAuditLog));

            EntityRegistry.RegisterType(typeof(SysRole));
            EntityRegistry.RegisterType(typeof(SysRoleOrg));
            EntityRegistry.RegisterType(typeof(SysPermGrant));
            EntityRegistry.RegisterType(typeof(SysUserGroup));
            EntityRegistry.RegisterType(typeof(SysUserGroupMember));
            EntityRegistry.RegisterType(typeof(SysUserGroupRole));
            EntityRegistry.RegisterType(typeof(SysRbacAuditLog));
            DbFactory.Db = Db;
            EntityRuntime.IdGenerator = new SnowflakeIdGenerator(workerId: 0);
            PluginAssemblyCatalog.Invalidate();
            PageViewResolver.ClearCache();

            // 缓存用例要能真的命中缓存：关掉失效后的防回写窗口，并清掉之前用例留下的窗口
            _originalGuardWindow = CurrentUserService.InvalidationGuardWindow;
            CurrentUserService.InvalidationGuardWindow = TimeSpan.Zero;
            CurrentUserService.InvalidateCache();

            Services = RegisterRbac(RegisterFramework(new ServiceCollection())).BuildServiceProvider();
        }

        protected SqlSugarClient Db { get; }

        protected ServiceProvider Services { get; }

        protected IUserGroupAppService Groups => Services.GetRequiredService<IUserGroupAppService>();

        protected IRolePermissionAppService RoleGrants => Services.GetRequiredService<IRolePermissionAppService>();

        public void Dispose()
        {
            CurrentUserService.InvalidationGuardWindow = _originalGuardWindow;
            CurrentUserService.InvalidateCache();
            PageViewResolver.ClearCache();
            Services.Dispose();
            Db.Dispose();
            try { AclTestDb.Release(_dbPath); } catch { }
                try { File.Delete(_dbPath); } catch { }
            GC.SuppressFinalize(this);
        }

        /// <summary>命令通道拿到的是 Shell 优先的复合容器，插件在 ConfigureServices 里登记的服务都在。</summary>
        protected ServiceProvider CreateHostServices()
            => RegisterRbac(RegisterFramework(new ServiceCollection())).BuildServiceProvider();

        private static IServiceCollection RegisterRbac(IServiceCollection services)
        {
            services.AddScoped<IRepository<SysRbacAuditLog>, AppendOnlyRepository<SysRbacAuditLog>>();
            services.AddScoped<IRbacAuditWriter, RbacAuditWriter>();
            services.AddScoped<IPermissionCacheInvalidator, PermissionCacheInvalidator>();
            services.AddScoped<IUserGroupAppService, UserGroupAppService>();
            services.AddScoped<IUserGroupMembership, UserGroupMembershipAdapter>();
            services.AddScoped<IOrgMembershipGuard, OrgMembershipGuard>();
            services.AddScoped<IUserPickScope, UserPickScope>();
            services.AddScoped<ACLPlugins.Data.Operations.Pipeline.ISaveMiddleware, RbacReactionsMiddleware>();
            services.AddScoped<IRolePermissionAppService, RolePermissionAppService>();
            services.AddScoped<IEffectiveAccessService, EffectiveAccessService>();
            return services;
        }

        private IServiceCollection RegisterFramework(IServiceCollection services)
        {
            services.AddSingleton<ISqlSugarClient>(Db);
            services.AddScoped<IDbContext, SqlSugarDbContext>();
            services.AddSingleton<ICurrentUserService>(new CurrentUserService(Db) { UserId = Operator, OrgId = "TEST", UserName = "授权管理员", IsAdmin = true });
            services.AddScoped<IUnitOfWorkManager, UnitOfWorkManager>();
            services.AddScoped(typeof(IUnitOfWork<>), typeof(SqlSugarUnitOfWork<>));
            services.AddScoped(typeof(IRepository<>), typeof(SqlSugarRepository<>));
            services.AddRowScopeServices();
            return services;
        }

        protected CurrentUserService SessionFor(string userCode, string? orgId = null)
        {
            var user = Db.Queryable<SysUser>().Where(x => x.UserCode == userCode).First();
            var activeOrg = orgId ?? (user == null ? null : Db.Queryable<SysUserOrg>().Where(x => x.UserId == user.Id && !x.IsDeleted).OrderBy(x => x.IsDefault, OrderByType.Desc).OrderBy(x => x.Id).Select(x => x.OrgId).First());
            return new(Db) { UserId = userCode, OrgId = activeOrg };
        }

        protected async Task<long> SeedUserAsync(string userCode, params string[] orgIds)
        {
            var id = NewId();
            await Db.Insertable(new SysUser { Id = id, UserCode = userCode, UserName = userCode, IsEnabled = true }).ExecuteCommandAsync();
            if (orgIds.Length == 0) orgIds = new[] { "TEST" };
            foreach (var orgId in orgIds)
            {
                if (!await Db.Queryable<SysOrg>().AnyAsync(x => x.OrgCode == orgId))
                    await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = orgId, OrgName = orgId, IsEnabled = true, IsLoginOrg = true }).ExecuteCommandAsync();
                await Db.Insertable(new SysUserOrg { Id = NewId(), UserId = id, OrgId = orgId }).ExecuteCommandAsync();
            }
            return id;
        }

        protected Task<long> SeedRoleAsync(string roleCode, params string[] permissionCodes)
            => SeedRoleAsync(roleCode, false, permissionCodes);

        /// <summary>普通角色默认落在 TEST。某个测试类的人和组不在 TEST 时，在构造里改成那个组织。</summary>
        protected string SeededRoleOrg { get; set; } = "TEST";

        protected async Task<long> SeedRoleAsync(string roleCode, bool isAdmin, params string[] permissionCodes)
        {
            var id = NewId();
            await Db.Insertable(new SysRole
            {
                Id = id,
                RoleCode = roleCode,
                RoleName = roleCode,
                IsEnabled = true,
                IsAdmin = isAdmin
            }).ExecuteCommandAsync();
            var roleOrg = isAdmin ? IHasOrg.Global : SeededRoleOrg;
            if (roleOrg != IHasOrg.Global && !await Db.Queryable<SysOrg>().AnyAsync(x => x.OrgCode == roleOrg))
                await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = roleOrg, OrgName = roleOrg, IsEnabled = true, IsLoginOrg = true }).ExecuteCommandAsync();
            await Db.Insertable(new SysRoleOrg { Id = NewId(), RoleId = id, OrgId = roleOrg }).ExecuteCommandAsync();
            foreach (var code in permissionCodes)
            {
                await Db.Insertable(new SysPermGrant { Id = NewId(), RoleId = id, PermissionCode = code }).ExecuteCommandAsync();
            }
            return id;
        }

        protected async Task SetRoleOrganizationsAsync(long roleId, params string[] orgIds)
        {
            await Db.Deleteable<SysRoleOrg>().Where(x => x.RoleId == roleId).ExecuteCommandAsync();
            foreach (var orgId in orgIds)
            {
                if (orgId != IHasOrg.Global && !await Db.Queryable<SysOrg>().AnyAsync(x => x.OrgCode == orgId))
                    await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = orgId, OrgName = orgId, IsEnabled = true, IsLoginOrg = true }).ExecuteCommandAsync();
                await Db.Insertable(new SysRoleOrg { Id = NewId(), RoleId = roleId, OrgId = orgId }).ExecuteCommandAsync();
            }
        }

        protected async Task AssignDirectRoleAsync(long userId, long roleId)
        {
            var membership = await Db.Queryable<SysUserOrg>().Where(x => x.UserId == userId && !x.IsDeleted).OrderBy(x => x.IsDefault, OrderByType.Desc).OrderBy(x => x.Id).FirstAsync();
            if (membership == null)
            {
                if (!await Db.Queryable<SysOrg>().AnyAsync(x => x.OrgCode == "TEST"))
                    await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "TEST", OrgName = "TEST", IsEnabled = true, IsLoginOrg = true }).ExecuteCommandAsync();
                membership = new SysUserOrg { Id = NewId(), UserId = userId, OrgId = "TEST" };
                await Db.Insertable(membership).ExecuteCommandAsync();
            }
            await Db.Insertable(new SysUserOrgRole { Id = NewId(), UserId = userId, RoleId = roleId }).ExecuteCommandAsync();
        }

        protected async Task<long> SeedGroupAsync(string groupCode, string? orgId = "TEST", bool enabled = true)
        {
            if (orgId != null && !await Db.Queryable<SysOrg>().AnyAsync(x => x.OrgCode == orgId))
                await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = orgId, OrgName = orgId, IsEnabled = true, IsLoginOrg = true }).ExecuteCommandAsync();
            var id = NewId();
            await Db.Insertable(new SysUserGroup { Id = id, GroupCode = groupCode, GroupName = groupCode, OrgId = orgId, IsEnabled = enabled })
                .ExecuteCommandAsync();
            return id;
        }

        protected async Task<List<SysRbacAuditLog>> AuditRowsAsync(RbacAuditChangeType changeType)
            => (await Db.Queryable<SysRbacAuditLog>().Where(r => r.ChangeType == changeType).ToListAsync())
                .OrderBy(r => r.OccurredAt)
                .ThenBy(r => r.Operation)
                .ToList();

        protected Task<List<long>> MemberIdsAsync(long groupId)
            => Db.Queryable<SysUserGroupMember>().Where(m => m.GroupId == groupId).Select(m => m.UserId).ToListAsync();

        protected static long NewId() => EntityRuntime.IdGenerator!.NewId<long>();
    }
}

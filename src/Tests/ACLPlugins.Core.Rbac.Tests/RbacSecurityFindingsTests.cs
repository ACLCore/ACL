using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using ACLPlugins.Tests;

namespace ACLPlugins.Core.Rbac.Tests;

public class RbacSecurityFindingsTests : RbacTestBase
{
    public RbacSecurityFindingsTests() => SeededRoleOrg = "A";
    [Fact]
    public async Task F2_UserViewRole_StillHasOrganizationCeiling_AndSwitchClearsScope()
    {
        var me = await SeedUserAsync("reader", "A", "B");
        var a = await SeedUserAsync("A-user", "A");
        var b = await SeedUserAsync("B-user", "B");
        var role = await SeedRoleAsync("all", PermissionCodes.UserView);
        await AssignDirectRoleAsync(me, role);
        var session = SessionFor("reader", "A");
        var guard = new OrgMembershipGuard(Db, session);
        var pick = new UserPickScope(guard, session);
        using var sp = new ServiceCollection().AddSingleton<ICurrentUserService>(session)
            .AddSingleton<IOrgMembershipGuard>(guard).AddSingleton<IUserPickScope>(pick).BuildServiceProvider();
        var rows = new UserAdminRowFilter();
        var filter = (System.Linq.Expressions.Expression<Func<SysUser, bool>>)(await rows.GetAsync(typeof(SysUser), sp))!;
        Assert.True(filter.Compile()(new SysUser { Id = a }));
        Assert.False(filter.Compile()(new SysUser { Id = b }));
        Assert.DoesNotContain(b, (await pick.GetPickableUserIdsAsync())!);
        session.OrgId = "B";
        filter = (System.Linq.Expressions.Expression<Func<SysUser, bool>>)(await rows.GetAsync(typeof(SysUser), sp))!;
        Assert.False(filter.Compile()(new SysUser { Id = a }));
        Assert.True(filter.Compile()(new SysUser { Id = b }));
        Assert.DoesNotContain(a, (await pick.GetPickableUserIdsAsync())!);
        session.OrgId = null;
        Assert.Empty((await pick.GetPickableUserIdsAsync())!);
    }

    [Fact]
    public async Task MembershipEditing_AllowsMultipleOrganizations_ButOnlyChangesManagedDestination()
    {
        var admin = await SeedUserAsync("org-admin", "A");
        var foreign = await SeedUserAsync("foreign", "B");
        var shared = await SeedUserAsync("shared", "A", "B");
        await Db.Updateable<SysUserOrg>().SetColumns(x => x.IsOrgAdmin == true).Where(x => x.UserId == admin).ExecuteCommandAsync();
        var guard = new OrgMembershipGuard(Db, SessionFor("org-admin", "A"));
        await guard.EnsureCanEditMembershipsOfAsync(foreign);
        await guard.EnsureCanManageMembershipAsync("A", false);
        await guard.EnsureCanEditMembershipsOfAsync(shared);
        await BusinessThrowAssert.ThrowsAsync(() => guard.EnsureCanManageMembershipAsync("B", false), "ForbiddenException", "FORBIDDEN");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task F8_DisabledModule_DeniesExistingGrantAndAdmin_OnNextOperation(bool admin)
    {
        var me = await SeedUserAsync("module-user", "A");
        await Db.Updateable<SysUser>().SetColumns(x => x.IsAdmin == admin).Where(x => x.Id == me).ExecuteCommandAsync();
        var role = await SeedRoleAsync("module-role", ViewA);
        await AssignDirectRoleAsync(me, role);
        await Db.Insertable(new SysModule { Id = NewId(), ModuleCode = "ACLPlugins.Test", DisplayName = "Test", IsEnabled = true }).ExecuteCommandAsync();
        var session = SessionFor("module-user", "A");
        using (AuthorizationOperation.Begin()) Assert.True(await session.HasPermissionAsync(ViewA));
        await Db.Updateable<SysModule>().SetColumns(x => x.IsEnabled == false).Where(x => x.ModuleCode == "ACLPlugins.Test").ExecuteCommandAsync();
        using (AuthorizationOperation.Begin())
        {
            Assert.False(await session.HasPermissionAsync(ViewA));
            if (!admin) Assert.DoesNotContain(ViewA, await session.GetGrantedPermissionsAsync());
        }
        await Db.Updateable<SysModule>().SetColumns(x => x.IsEnabled == true).Where(x => x.ModuleCode == "ACLPlugins.Test").ExecuteCommandAsync();
        using (AuthorizationOperation.Begin()) Assert.True(await session.HasPermissionAsync(ViewA));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task F8_CustomPageActions_FollowModuleDisableAndReenable_WithRealAuthorization(bool admin)
    {
        var me = await SeedUserAsync("page-user", "A");
        await Db.Updateable<SysUser>().SetColumns(x => x.IsAdmin == admin).Where(x => x.Id == me).ExecuteCommandAsync();
        var role = await SeedRoleAsync("page-role", ViewA, AddA);
        await AssignDirectRoleAsync(me, role);
        await Db.Insertable(new SysModule { Id = NewId(), ModuleCode = "ACLPlugins.Test", DisplayName = "Test", IsEnabled = true }).ExecuteCommandAsync();
        var session = SessionFor("page-user", "A");
        var page = new ACLPlugins.Core.AppResource { Code = "DocA",
            CustomActions = { new ACLPlugins.Core.PageAction("Add", "新增") } };
        using (AuthorizationOperation.Begin())
            Assert.Equal(new[] { "View", "Add" }, await ACLPlugins.Core.Security.PageActionAccess.GrantedKeysAsync(session, "Test", page));

        await Db.Updateable<SysModule>().SetColumns(x => x.IsEnabled == false).Where(x => x.ModuleCode == "ACLPlugins.Test").ExecuteCommandAsync();
        using (AuthorizationOperation.Begin())
        {
            Assert.False(await session.HasPermissionAsync(ViewA));
            Assert.False(await session.HasPermissionAsync(AddA));
            Assert.Empty(await ACLPlugins.Core.Security.PageActionAccess.GrantedKeysAsync(session, "Test", page));
        }

        await Db.Updateable<SysModule>().SetColumns(x => x.IsEnabled == true).Where(x => x.ModuleCode == "ACLPlugins.Test").ExecuteCommandAsync();
        using (AuthorizationOperation.Begin())
            Assert.Equal(new[] { "View", "Add" }, await ACLPlugins.Core.Security.PageActionAccess.GrantedKeysAsync(session, "Test", page));
    }

    [Fact]
    public async Task AuthorizationSnapshotFailure_DoesNotReturnCachedAdministratorWildcard()
    {
        var id = await SeedUserAsync("cache-admin");
        await Db.Updateable<SysUser>().SetColumns(x => x.IsAdmin == true).Where(x => x.Id == id).ExecuteCommandAsync();
        var current = new CurrentUserService(Db) { UserId = "cache-admin", IsAdmin = true };
        using (AuthorizationOperation.Begin()) Assert.Contains("*", await current.GetGrantedPermissionsAsync());
        Db.DbMaintenance.DropTable<SysModule>();
        using (AuthorizationOperation.Begin())
        {
            Assert.False(await current.HasPermissionAsync(ViewA));
            Assert.Empty(await current.GetGrantedPermissionsAsync());
        }
    }

    [Fact]
    public async Task F2_GatewayListAndExport_IncludeSharedMembers_ExcludeForeignOnlyMembers()
    {
        var me = await SeedUserAsync("list-reader", "A", "B");
        var a = await SeedUserAsync("A-only", "A");
        var shared = await SeedUserAsync("A-and-B", "A", "B");
        var foreign = await SeedUserAsync("B-only", "B");
        var role = await SeedRoleAsync("list-all", PermissionCodes.UserView);
        await AssignDirectRoleAsync(me, role);
        var current = SessionFor("list-reader", "A");
        using var sp = new ServiceCollection().AddSingleton<SqlSugar.ISqlSugarClient>(Db)
            .AddSingleton<ICurrentUserService>(current).AddScoped<IOrgMembershipGuard, OrgMembershipGuard>()
            .AddScoped<IUserPickScope, UserPickScope>().AddScoped<IEntityRowFilterByName, UserAdminRowFilter>()
            .AddScoped(typeof(IRepository<>), typeof(SqlSugarRepository<>)).AddRowScopeServices().BuildServiceProvider();
        EntityRegistry.RegisterType(typeof(SysUser));
        var gateway = new DataOperations(sp);
        var page = await gateway.GetAllPagedAsync(nameof(SysUser), pageIndex: 1, pageSize: 1);
        Assert.Equal(3, page.Total);
        var seen = new List<long>();
        for (var i = 1; i <= 3; i++)
            seen.Add(((SysUser)Assert.Single((await gateway.GetAllPagedAsync(nameof(SysUser), pageIndex: i, pageSize: 1)).Items)).Id);
        Assert.Equal(new[] { me, a, shared }.Order(), seen.Order());
        using var file = await gateway.ExportToExcelAsync(nameof(SysUser), new ACLPlugins.Data.Operations.DTOs.ExportRequestDto());
        using var zip = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Read);
        var xml = string.Join("\n", zip.Entries.Where(e => e.FullName.EndsWith(".xml")).Select(e => {
            using var reader = new StreamReader(e.Open()); return reader.ReadToEnd();
        }));
        Assert.Contains("A-only", xml);
        Assert.Contains("A-and-B", xml);
        Assert.DoesNotContain("B-only", xml);
    }

    [Fact]
    public async Task UserGraph_IgnoresNestedRoles_BecauseMembershipSaveDoesNotAssignThem()
    {
        var user = await SeedUserAsync("nested", "A");
        var membership = await Db.Queryable<SysUserOrg>().Where(x => x.UserId == user).SingleAsync();
        var role = await SeedRoleAsync("nested-role", ViewA);
        await Db.Insertable(new SysUserOrgRole { Id = NewId(), UserId = user, RoleId = role }).ExecuteCommandAsync();
        EntityRegistry.RegisterType(typeof(SysUser));
        EntityRegistry.RegisterType(typeof(SysUserOrg));
        EntityRegistry.RegisterType(typeof(SysUserOrgRole));
        await new DataOperations(Services).SaveAsync(nameof(SysUser), JsonSerializer.SerializeToElement(new {
            Id = user, UserCode = "nested", UserName = "nested", IsEnabled = true,
            UserOrgs = new[] { new { membership.Id, UserId = user, OrgId = "A", membership.IsDefault,
                membership.IsOrgAdmin, Roles = Array.Empty<object>() } }
        }));
        var grant = Assert.Single(await Db.Queryable<SysUserOrgRole>().ToListAsync());
        Assert.Equal(role, grant.RoleId);
        Assert.True(await SessionFor("nested", "A").HasPermissionAsync(ViewA));
    }

    [Fact]
    public async Task NestedRoles_ExplicitEmptyClearsOnlyThatOrganization_OmittedRolesStayIntact()
    {
        var user = await SeedUserAsync("role-patch", "A", "B");
        var links = await Db.Queryable<SysUserOrg>().Where(x => x.UserId == user).ToListAsync();
        var a = links.Single(x => x.OrgId == "A");
        var b = links.Single(x => x.OrgId == "B");
        await Db.Updateable<SysUserOrg>().SetColumns(x => x.IsDefault == true).Where(x => x.Id == a.Id).ExecuteCommandAsync();
        var roleA = await SeedRoleAsync("role-A", ViewA);
        var roleB = await SeedRoleAsync("role-B", ViewB);
        await Db.Insertable(new[] {
            new SysUserOrgRole { Id = NewId(), UserId = user, RoleId = roleA },
            new SysUserOrgRole { Id = NewId(), UserId = user, RoleId = roleB }
        }).ExecuteCommandAsync();
        EntityRegistry.RegisterType(typeof(SysUser));
        var payload = JsonSerializer.SerializeToElement(new {
            Id = user, UserCode = "role-patch", UserName = "role-patch", IsEnabled = true,
            UserOrgs = new object[] {
                new { a.Id, UserId = user, OrgId = "A", IsDefault = true, Roles = Array.Empty<object>() },
                new { b.Id, UserId = user, OrgId = "B", IsDefault = false, }
            }
        });
        await new DataOperations(Services).SaveAsync(nameof(SysUser), payload);
        Assert.Equal(user, (await Db.Queryable<SysUserOrgRole>().Where(x => x.RoleId == roleA).SingleAsync()).UserId);
        Assert.Equal(user, (await Db.Queryable<SysUserOrgRole>().Where(x => x.RoleId == roleB).SingleAsync()).UserId);
        Assert.Equal(2, await Db.Queryable<SysUserOrg>().Where(x => x.UserId == user).CountAsync());
    }

    [Fact]
    public async Task OrganizationRole_CanBePreparedForDisabledAccount_WithoutEnablingIt()
    {
        var user = await SeedUserAsync("disabled-role-setup", "A");
        await Db.Updateable<SysUser>().SetColumns(x => x.IsEnabled == false).Where(x => x.Id == user).ExecuteCommandAsync();
        var membership = await Db.Queryable<SysUserOrg>().Where(x => x.UserId == user).SingleAsync();
        var role = await SeedRoleAsync("prepared-role", ViewA);
        EntityRegistry.RegisterType(typeof(SysUserOrgRole));
        await new DataOperations(Services).SaveAsync(nameof(SysUserOrgRole), JsonSerializer.SerializeToElement(new { UserId = user, RoleId = role }));
        Assert.Equal(role, Assert.Single(await Db.Queryable<SysUserOrgRole>().ToListAsync()).RoleId);
        Assert.False((await Db.Queryable<SysUser>().InSingleAsync(user)).IsEnabled);
    }

    [Fact]
    public async Task UserGraph_IgnoresAnInvalidNestedRole_AndStillSavesTheUser()
    {
        var user = await SeedUserAsync("rollback", "A");
        var membership = await Db.Queryable<SysUserOrg>().Where(x => x.UserId == user).SingleAsync();
        EntityRegistry.RegisterType(typeof(SysUser));
        await new DataOperations(Services).SaveAsync(nameof(SysUser), JsonSerializer.SerializeToElement(new {
            Id = user, UserCode = "rollback", UserName = "renamed", IsEnabled = true,
            UserOrgs = new[] { new { membership.Id, UserId = user, OrgId = "A", Roles = new[] { new { RoleId = 999999L } } } }
        }));
        Assert.Equal("renamed", (await Db.Queryable<SysUser>().InSingleAsync(user)).UserName);
        Assert.Empty(await Db.Queryable<SysUserOrgRole>().ToListAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoginOrganizationFlag_CanBeChanged_AndRevokesExistingSessions(bool original)
    {
        var user = await SeedUserAsync("toggle-user", "toggle");
        var org = await Db.Queryable<SysOrg>().FirstAsync(x => x.OrgCode == "toggle");
        await Db.Updateable<SysOrg>().SetColumns(x => x.IsLoginOrg == original).Where(x => x.Id == org.Id).ExecuteCommandAsync();
        var before = (await Db.Queryable<SysUser>().InSingleAsync(user)).SecurityStamp;
        EntityRegistry.RegisterType(typeof(SysOrg));
        var gateway = new DataOperations(Services);
        await gateway.SaveAsync(nameof(SysOrg), JsonSerializer.SerializeToElement(new {
            org.Id, org.OrgCode, org.OrgName, IsLoginOrg = !original
        }));
        Assert.Equal(!original, (await Db.Queryable<SysOrg>().InSingleAsync(org.Id)).IsLoginOrg);
        Assert.NotEqual(before, (await Db.Queryable<SysUser>().InSingleAsync(user)).SecurityStamp);
        Assert.True(await Db.Queryable<SysUserOrg>().AnyAsync(x => x.UserId == user && x.OrgId == "toggle" && !x.IsDeleted));
    }
}

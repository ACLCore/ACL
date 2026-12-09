using System.Linq.Expressions;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac.Tests;

public class RoleOrganizationIntegrityTests : RbacTestBase
{
    [Fact]
    public async Task RoleRows_RequireBothRoleOrganizationAndMembership()
    {
        var admin = await SeedUserAsync("org-admin", "A");
        await Db.Updateable<SysUserOrg>().SetColumns(x => x.IsOrgAdmin == true)
            .Where(x => x.UserId == admin).ExecuteCommandAsync();
        var user = await SeedUserAsync("shared-user", "A", "B");
        var outside = await SeedUserAsync("outside-user", "B");
        var roles = new[]
        {
            new SysRole { Id = NewId(), RoleCode = "reader-A", RoleName = "reader-A" },
            new SysRole { Id = NewId(), RoleCode = "reader-B", RoleName = "reader-B" },
            new SysRole { Id = NewId(), RoleCode = "reader-global", RoleName = "reader-global" }
        };
        await Db.Insertable(roles).ExecuteCommandAsync();
        await Db.Insertable(new[]
        {
            new SysRoleOrg { Id = NewId(), RoleId = roles[0].Id, OrgId = "A" },
            new SysRoleOrg { Id = NewId(), RoleId = roles[1].Id, OrgId = "B" },
            new SysRoleOrg { Id = NewId(), RoleId = roles[2].Id, OrgId = IHasOrg.Global }
        }).ExecuteCommandAsync();
        var links = roles.Select(role => new SysUserOrgRole { Id = NewId(), UserId = user, RoleId = role.Id })
            .Append(new SysUserOrgRole { Id = NewId(), UserId = outside, RoleId = roles[0].Id }).ToArray();
        await Db.Insertable(links).ExecuteCommandAsync();
        using var services = new ServiceCollection()
            .AddSingleton<SqlSugar.ISqlSugarClient>(Db)
            .AddSingleton<ICurrentUserService>(SessionFor("org-admin", "A"))
            .AddScoped<IOrgMembershipGuard, OrgMembershipGuard>().BuildServiceProvider();
        var filter = (Expression<Func<SysUserOrgRole, bool>>)(await new UserOrgAuthorizationRowFilter()
            .GetAsync(typeof(SysUserOrgRole), services))!;
        var visible = await Db.Queryable<SysUserOrgRole>().Where(filter).ToListAsync();
        Assert.Equal(links[0].Id, Assert.Single(visible).Id);
        Assert.Null(await new UserOrgAuthorizationRowFilter().GetAsync(typeof(SysUserOrgRole), Services));
    }

    [Fact]
    public async Task OrganizationAdminCannotEditPermissionsForRoleSharedAcrossOrganizations()
    {
        var user = await SeedUserAsync("org-admin", "A");
        await Db.Updateable<SysUserOrg>().SetColumns(x => x.IsOrgAdmin == true)
            .Where(x => x.UserId == user).ExecuteCommandAsync();
        var role = await SeedRoleAsync("shared-role", ViewA);
        await SetRoleOrganizationsAsync(role, "A", "B");

        var actor = SessionFor("org-admin", "A");
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            SysRoleRules.EnsureCanGrantAsync(actor, Db, role, Array.Empty<string>()));
    }

    [Fact]
    public async Task OrganizationAdminRoleList_ExcludesRolesSharedAcrossOrganizations()
    {
        SeededRoleOrg = "A";
        var admin = await SeedUserAsync("role-list-admin", "A");
        await Db.Updateable<SysUserOrg>().SetColumns(x => x.IsOrgAdmin == true)
            .Where(x => x.UserId == admin).ExecuteCommandAsync();
        var localRole = await SeedRoleAsync("role-local", ViewA);
        var sharedRole = await SeedRoleAsync("role-shared", ViewA);
        await SetRoleOrganizationsAsync(sharedRole, "A", "B");

        using var services = new ServiceCollection()
            .AddSingleton<SqlSugar.ISqlSugarClient>(Db)
            .AddSingleton<ICurrentUserService>(SessionFor("role-list-admin", "A"))
            .BuildServiceProvider();
        var filter = (Expression<Func<SysRole, bool>>)(await new RoleRowFilter().GetAsync(typeof(SysRole), services))!;
        var visibleIds = await Db.Queryable<SysRole>().Where(filter).Select(role => role.Id).ToListAsync();

        Assert.Contains(localRole, visibleIds);
        Assert.DoesNotContain(sharedRole, visibleIds);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OrganizationDeletion_RejectsReferencedRoleEvenWhenDisabled(bool enabled)
    {
        var org = new SysOrg { Id = NewId(), OrgCode = "A", OrgName = "A", IsLoginOrg = true };
        await Db.Insertable(org).ExecuteCommandAsync();
        var role = new SysRole { Id = NewId(), RoleCode = "reader", RoleName = "reader", IsEnabled = enabled };
        await Db.Insertable(role).ExecuteCommandAsync();
        await Db.Insertable(new SysRoleOrg { Id = NewId(), RoleId = role.Id, OrgId = "A" }).ExecuteCommandAsync();
        // A partial/forged delete payload must still check the stored organization.
        await Assert.ThrowsAsync<ConflictException>(() =>
            SysOrgRules.OnSavingAsync(new SysOrg { Id = org.Id, OrgCode = "OTHER" }, DataAction.Delete, Services));
        await SysRoleRules.OnSavingAsync(role, DataAction.Delete, Services);
        await Db.Deleteable<SysRole>().In(role.Id).ExecuteCommandAsync();
        await SysOrgRules.OnSavingAsync(org, DataAction.Delete, Services);
    }

    [Fact]
    public async Task MembershipUniqueKey_RejectsDuplicateAndAllowsRejoinAfterRepositoryDeletion()
    {
        var user = await SeedUserAsync("member", "A", "B");
        var original = await Db.Queryable<SysUserOrg>().Where(x => x.UserId == user && x.OrgId == "A").SingleAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => Db.Insertable(
            new SysUserOrg { Id = NewId(), UserId = user, OrgId = "A" }).ExecuteCommandAsync());
        var repo = Services.GetRequiredService<IRepository<SysUserOrg>>();
        await SysUserOrgRules.OnSavingAsync(original, DataAction.Delete, Services);
        await repo.DeleteAsync(original);
        Assert.False(await Db.Queryable<SysUserOrg>().ClearFilter().AnyAsync(x => x.Id == original.Id));
        await repo.InsertAsync(new SysUserOrg { UserId = user, OrgId = "A" });
        Assert.Equal(2, await Db.Queryable<SysUserOrg>().CountAsync(x => x.UserId == user));
    }
}

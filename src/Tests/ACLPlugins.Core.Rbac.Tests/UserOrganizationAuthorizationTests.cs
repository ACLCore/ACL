using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac.Tests;

public partial class UserOrganizationAuthorizationTests : RbacTestBase
{
    public UserOrganizationAuthorizationTests() => SeededRoleOrg = "A";
    private async Task<(long User, SysUserOrg Membership)> SetupAsync(bool grant = true)
    {
        var a = new SysOrg { Id = NewId(), OrgCode = "A", OrgName = "A镇", IsEnabled = true, IsLoginOrg = true };
        var b = new SysOrg { Id = NewId(), OrgCode = "B", OrgName = "B工厂", IsEnabled = true, IsLoginOrg = true };
        await Db.Insertable(new[] { a, b }).ExecuteCommandAsync();
        for (var n = 1; n <= 10; n++)
            await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "A" + n, OrgName = "村居" + n, ParentId = a.Id, IsEnabled = true }).ExecuteCommandAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "B1", OrgName = "车间1", ParentId = b.Id, IsEnabled = true }).ExecuteCommandAsync();
        var user = await SeedUserAsync("member");
        var link = new SysUserOrg { Id = NewId(), UserId = user, OrgId = "A", IsDefault = true };
        await Db.Insertable(link).ExecuteCommandAsync();
        if (grant)
        {
            var role = await SeedRoleAsync("scope-operator", "*");
            await Db.Insertable(new SysUserOrgRole { Id = NewId(), UserId = user, RoleId = role }).ExecuteCommandAsync();
        }
        return (user, link);
    }

    private Task<int> SelectAsync(long membership, params string[] codes) => Db.Insertable(codes.Select(c => new SysUserOrgScope
        { Id = NewId(), UserOrgId = membership, NodeCode = c }).ToList()).ExecuteCommandAsync();

    [Fact]
    public async Task SpecifiedNodes_AreExact_AndDoNotGrantSiblingsOrFutureChildren()
    {
        var (_, link) = await SetupAsync();
        await SelectAsync(link.Id, "A1", "A2", "A3");
        var parent = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "A1").FirstAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "A1child", OrgName = "网格", ParentId = parent.Id, IsEnabled = true }).ExecuteCommandAsync();
        var scope = new OrganizationDataScope(Db, SessionFor("member", "A"));
        Assert.Equal(new[] { "A1", "A2", "A3" }, (await scope.GetNodeCodesAsync(ViewA)).OrderBy(x => x));
        Assert.Empty(await new OrganizationDataScope(Db, SessionFor("member", "B")).GetNodeCodesAsync(ViewA));
    }

    [Fact]
    public async Task SelectingAllCurrentNodes_DoesNotIncludeFutureNodes_OrAnotherOrganization()
    {
        var (_, link) = await SetupAsync();
        await SelectAsync(link.Id, (await Db.Queryable<SysOrg>().Where(x => x.OrgCode.StartsWith("A")).Select(x => x.OrgCode).ToListAsync()).ToArray());
        var root = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "A").FirstAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "A11", OrgName = "新村", ParentId = root.Id, IsEnabled = true }).ExecuteCommandAsync();
        var codes = await new OrganizationDataScope(Db, SessionFor("member", "A")).GetNodeCodesAsync(ViewA);
        Assert.Equal(10, codes.Count);
        Assert.DoesNotContain("A", codes);
        Assert.DoesNotContain("A11", codes);
        Assert.DoesNotContain("B1", codes);
    }

    [Fact]
    public async Task OrganizationBoundary_CannotBeGrantedAsNode_AndLegacyRootIsIgnored()
    {
        var (_, link) = await SetupAsync();
        await SelectAsync(link.Id, "A");
        Assert.Empty(await new OrganizationDataScope(Db, SessionFor("member", "A")).GetNodeCodesAsync(ViewA));
        await Assert.ThrowsAsync<ACLPlugins.Abstractions.Routing.InvalidRequestException>(() =>
            SysUserOrgScopeRules.OnSavingAsync(new SysUserOrgScope { UserOrgId = link.Id, NodeCode = "A" },
                DataAction.Insert, Services));
    }

    [Fact]
    public async Task EmptyScope_DeniesAll()
    {
        await SetupAsync();
        Assert.Empty(await new OrganizationDataScope(Db, SessionFor("member", "A")).GetNodeCodesAsync(ViewA));
    }

    [Fact]
    public async Task DisabledOrMovedNode_ImmediatelyLeavesScope()
    {
        var (_, link) = await SetupAsync();
        await SelectAsync(link.Id, "A1", "A2");
        var b = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "B").FirstAsync();
        await Db.Updateable<SysOrg>().SetColumns(x => x.IsEnabled == false).Where(x => x.OrgCode == "A1").ExecuteCommandAsync();
        await Db.Updateable<SysOrg>().SetColumns(x => x.ParentId == b.Id).Where(x => x.OrgCode == "A2").ExecuteCommandAsync();
        Assert.Empty(await new OrganizationDataScope(Db, SessionFor("member", "A")).GetNodeCodesAsync(ViewA));
    }

    [Fact]
    public async Task SwitchOrganization_UsesOnlyItsRoles_AndDoesNotReuseCachedPermissions()
    {
        var (user, a) = await SetupAsync(grant: false);
        var b = new SysUserOrg { Id = NewId(), UserId = user, OrgId = "B", };
        await Db.Insertable(b).ExecuteCommandAsync();
        var r1 = await SeedRoleAsync("processor", AddA);
        var r2 = await SeedRoleAsync("reader", ViewB);
        await SetRoleOrganizationsAsync(r2, "B");
        await Db.Insertable(new[] {
            new SysUserOrgRole { Id = NewId(), UserId = user, RoleId = r1 },
            new SysUserOrgRole { Id = NewId(), UserId = user, RoleId = r2 }
        }).ExecuteCommandAsync();
        var current = SessionFor("member", "A");
        Assert.Equal(new[] { AddA, ViewA }, (await current.GetGrantedPermissionsAsync()).OrderBy(x => x));
        current.OrgId = "B";
        Assert.Equal(new[] { ViewB }, await current.GetGrantedPermissionsAsync());
        current.OrgId = "A";
        Assert.Equal(new[] { AddA, ViewA }, (await current.GetGrantedPermissionsAsync()).OrderBy(x => x));
    }

    [Fact]
    public async Task OneRoleCanApplyToMultipleOrganizations_WhileUserSwitchesActiveOrganization()
    {
        var user = await SeedUserAsync("multi-org-role", "A", "B");
        var role = await SeedRoleAsync("shared-reader", ViewA);
        await SetRoleOrganizationsAsync(role, "A", "B");
        await AssignDirectRoleAsync(user, role);

        var roleScopes = await SysRoleOrganizations.GetOrgCodesAsync(Db, role);
        Assert.Equal(new[] { "A", "B" }, roleScopes);
        Assert.Single(await Db.Queryable<SysUserOrgRole>()
            .Where(x => x.UserId == user && x.RoleId == role && !x.IsDeleted).ToListAsync());

        var session = SessionFor("multi-org-role", "A");
        Assert.True(await session.HasPermissionAsync(ViewA));
        session.OrgId = "B";
        Assert.True(await session.HasPermissionAsync(ViewA));
    }

    [Fact]
    public async Task UnaffiliatedUser_GrantRole_GainsEveryRoleOrganization_WithFirstCodeAsDefault()
    {
        var userId = NewId();
        await Db.Insertable(new SysUser { Id = userId, UserCode = "bare_role", UserName = "bare_role", IsEnabled = true }).ExecuteCommandAsync();
        var role = await SeedRoleAsync("bare-reader", ViewA);
        await SetRoleOrganizationsAsync(role, "B", "A");

        await RoleOrgGrant.GrantAsync(Services, userId, role);

        var orgs = await Db.Queryable<SysUserOrg>().Where(x => x.UserId == userId && !x.IsDeleted).OrderBy(x => x.OrgId).ToListAsync();
        Assert.Equal(new[] { "A", "B" }, orgs.Select(x => x.OrgId).ToArray());
        Assert.Equal("A", Assert.Single(orgs, x => x.IsDefault).OrgId);
        Assert.All(orgs, x => Assert.False(x.IsOrgAdmin));
        Assert.Single(await Db.Queryable<SysUserOrgRole>().Where(x => x.UserId == userId && x.RoleId == role && !x.IsDeleted).ToListAsync());
    }

    [Fact]
    public async Task UserInAnotherOrganization_StillCannotReceiveRoleOutsideThatOrganization()
    {
        var userId = await SeedUserAsync("other-org-role", "B");
        var role = await SeedRoleAsync("only-a", ViewA);
        await SetRoleOrganizationsAsync(role, "A");

        var ex = await Assert.ThrowsAsync<ACLPlugins.Abstractions.Routing.InvalidRequestException>(
            () => RoleOrgGrant.GrantAsync(Services, userId, role));

        Assert.Equal("用户必须先加入角色适用的组织，才能分配该角色。", ex.Message);
        Assert.Equal(new[] { "B" }, await Db.Queryable<SysUserOrg>().Where(x => x.UserId == userId).Select(x => x.OrgId).ToListAsync());
    }

    [Fact]
    public async Task UnaffiliatedUser_CanReceiveGlobalRole_WithoutCreatingOrganization()
    {
        var userId = NewId();
        await Db.Insertable(new SysUser { Id = userId, UserCode = "bare_global", UserName = "bare_global", IsEnabled = true }).ExecuteCommandAsync();
        var role = await SeedRoleAsync("bare-global", ViewA);
        await SetRoleOrganizationsAsync(role, "*");

        await RoleOrgGrant.GrantAsync(Services, userId, role);

        Assert.Empty(await Db.Queryable<SysUserOrg>().Where(x => x.UserId == userId).ToListAsync());
        Assert.Single(await Db.Queryable<SysUserOrgRole>().Where(x => x.UserId == userId && x.RoleId == role && !x.IsDeleted).ToListAsync());
    }

    [Fact]
    public async Task ScopeValidation_RejectsOtherOrganization_AndAdminRole()
    {
        var (_, link) = await SetupAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => SysUserOrgScopeRules.OnSavingAsync(
            new SysUserOrgScope { UserOrgId = link.Id, NodeCode = "B1" }, DataAction.Insert, Services));
        var role = await SeedRoleAsync("platform", true);
        await Assert.ThrowsAnyAsync<Exception>(() => SysUserOrgRoleRules.OnSavingAsync(
            new SysUserOrgRole { UserId = link.UserId, RoleId = role }, DataAction.Insert, Services));
        await SysUserOrgScopeRules.OnSavingAsync(new SysUserOrgScope { UserOrgId = link.Id, NodeCode = "A1" }, DataAction.Insert, Services);
    }

    [Fact]
    public async Task NodeFilter_ProtectsReadOldAndNewValues_AndFailsClosedWithoutProvider()
    {
        var (_, link) = await SetupAsync();
        await SelectAsync(link.Id, "A1", "A2", "A3");
        var current = SessionFor("member", "A");
        using var services = new ServiceCollection().AddSingleton<ICurrentUserService>(current)
            .AddSingleton<IOrganizationDataScope>(new OrganizationDataScope(Db, current)).AddRowScopeServices().BuildServiceProvider();
        var good = new ScopedOrder { OrgId = "A", NodeCode = "A1" };
        var sibling = new ScopedOrder { OrgId = "A", NodeCode = "A4" };
        var foreign = new ScopedOrder { OrgId = "B", NodeCode = "A1" };
        Assert.True(await EntityRowFilters.AllowsAsync(good, services));
        Assert.True(await EntityRowFilters.AllowsNewValueAsync(good, services));
        Assert.False(await EntityRowFilters.AllowsAsync(sibling, services));
        Assert.False(await EntityRowFilters.AllowsNewValueAsync(sibling, services));
        Assert.False(await EntityRowFilters.AllowsAsync(foreign, services));
        using var missing = new ServiceCollection().AddSingleton<ICurrentUserService>(current).AddRowScopeServices().BuildServiceProvider();
        Assert.False(await EntityRowFilters.AllowsAsync(good, missing));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Gateway_MembershipSnapshotPreservesRoles_ExplicitRoleEditRejectsScopesToo(bool editRoles)
    {
        var (user, link) = await SetupAsync(grant: false);
        var role = await SeedRoleAsync("new", ViewA);
        EntityRegistry.RegisterType(typeof(SysUserOrg));
        EntityRegistry.RegisterType(typeof(SysUserOrgRole));
        EntityRegistry.RegisterType(typeof(SysUserOrgScope));
        var before = await Db.Queryable<SysUserOrgScope>().CountAsync();
        var payload = JsonSerializer.SerializeToElement(new {
            Id = link.Id, UserId = user, OrgId = "A", Roles = new[] { new { RoleId = role } },
            __editedChildren = editRoles ? new[] { "Roles", "Scopes" } : new[] { "Scopes" },
            Scopes = new[] { new { NodeCode = "A1" }, new { NodeCode = "A2" }, new { NodeCode = "A3" } }
        });
        var gateway = new DataOperations(Services);
        if (editRoles)
            await Assert.ThrowsAsync<ACLPlugins.Abstractions.Routing.InvalidRequestException>(() => gateway.SaveAsync(nameof(SysUserOrg), payload));
        else
            await gateway.SaveAsync(nameof(SysUserOrg), payload);
        Assert.Equal(editRoles ? before : 3, await Db.Queryable<SysUserOrgScope>().CountAsync());
        Assert.Empty(await Db.Queryable<SysUserOrgRole>().ToListAsync());
    }

    [Fact]
    public void FrameworkMapping_HandlesNavigationWithoutLegacyAttributes()
    {
        var membership = new SysUserOrg { Id = NewId(), OrgId = "A" };
        membership.Scopes.Add(new SysUserOrgScope { UserOrgId = membership.Id, NodeCode = "A1" });
        var json = JsonSerializer.Serialize(membership, ACLPlugins.Abstractions.Json.AclJsonDefaults.Options);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.TryGetProperty("scopes", out var scopes));
        Assert.False(scopes[0].TryGetProperty("userOrg", out _));
        Assert.DoesNotContain(Db.EntityMaintenance.GetEntityInfo<SysUserOrg>().Columns, c => !c.IsIgnore && c.PropertyName == "Scopes");
        Assert.DoesNotContain(Db.EntityMaintenance.GetEntityInfo<SysUserOrgScope>().Columns, c => !c.IsIgnore && c.PropertyName == "UserOrg");
    }

    [Fact]
    public async Task Repository_ReadAndWrite_EnforcesSelectedNodes()
    {
        var (_, link) = await SetupAsync();
        await SelectAsync(link.Id, "A1");
        Db.CodeFirst.InitTables<StoredOrder>();
        await Db.Insertable(new[] {
            new StoredOrder { Id = NewId(), OrgId = "A", NodeCode = "A1" },
            new StoredOrder { Id = NewId(), OrgId = "A", NodeCode = "A4" },
            new StoredOrder { Id = NewId(), OrgId = "B", NodeCode = "A1" }
        }).ExecuteCommandAsync();
        var current = SessionFor("member", "A");
        using var services = new ServiceCollection().AddSingleton<ICurrentUserService>(current)
            .AddSingleton<IOrganizationDataScope>(new OrganizationDataScope(Db, current)).AddRowScopeServices().BuildServiceProvider();
        var repo = new SqlSugarRepository<StoredOrder>(Db, current, services);
        var visible = Assert.Single(await repo.GetListAsync());
        Assert.Equal(1, await repo.GetCountAsync());
        var forbidden = await Db.Queryable<StoredOrder>().Where(x => x.NodeCode == "A4").FirstAsync();
        Assert.Null(await repo.FindAsync(forbidden.Id));
        await Assert.ThrowsAnyAsync<Exception>(() => repo.DeleteAsync(forbidden));
        visible.NodeCode = "A4";
        await Assert.ThrowsAnyAsync<Exception>(() => repo.UpdateAsync(visible));
        Assert.Equal("A1", (await Db.Queryable<StoredOrder>().InSingleAsync(visible.Id)).NodeCode);
    }

    public partial class StoredOrder : OrgEntity, IHasOrgNode
    {
        public partial string NodeCode { get; set; }
    }

    public class ScopedOrder : IHasOrgNode
    {
        public string OrgId { get; set; } = "";
        public string EnterpriseId { get; set; } = "*";
        public string NodeCode { get; set; } = "";
    }
}

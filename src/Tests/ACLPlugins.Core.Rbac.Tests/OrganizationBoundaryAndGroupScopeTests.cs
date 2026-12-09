using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Data.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
namespace ACLPlugins.Core.Rbac.Tests;

public class OrganizationBoundaryAndGroupScopeTests : RbacTestBase
{
    public OrganizationBoundaryAndGroupScopeTests() => SeededRoleOrg = "A";
    [Fact]
    public void LoginBoundary_RejectsInternalMissingDisabledAndCyclicAncestors_StopsAtNestedBoundary()
    {
        var root = new SysOrg { Id = 1, OrgCode = "A", IsLoginOrg = true, IsEnabled = true };
        var child = new SysOrg { Id = 2, OrgCode = "A1", ParentId = 1, IsEnabled = true };
        var nested = new SysOrg { Id = 3, OrgCode = "B", ParentId = 1, IsLoginOrg = true, IsEnabled = true };
        var leaf = new SysOrg { Id = 4, OrgCode = "B1", ParentId = 3, IsEnabled = true };
        var rows = new[] { root, child, nested, leaf };
        Assert.Equal(new[] { "A", "A1" }, OrganizationScopeNodes.Eligible(rows, "A"));
        Assert.Empty(OrganizationScopeNodes.Eligible(rows, "A1"));
        Assert.Equal(new[] { "B", "B1" }, OrganizationScopeNodes.Eligible(rows, "B"));
        root.IsEnabled = false;
        Assert.Empty(OrganizationScopeNodes.Eligible(rows, "B"));
        root.IsEnabled = true; root.ParentId = 99;
        Assert.Empty(OrganizationScopeNodes.Eligible(rows, "A"));
        root.ParentId = 2;
        Assert.Empty(OrganizationScopeNodes.Eligible(rows, "A"));
    }

    [Fact]
    public async Task SeparateGroups_DoNotCrossMultiplyActionsAndNodes_AndRevocationIsImmediate()
    {
        var user = await SeedUserAsync("scoped", "A", "B");
        var root = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "A").FirstAsync();
        await Db.Insertable(new[] {
            new SysOrg { Id = NewId(), OrgCode = "A1", OrgName = "A1", ParentId = root.Id, IsEnabled = true },
            new SysOrg { Id = NewId(), OrgCode = "A2", OrgName = "A2", ParentId = root.Id, IsEnabled = true }
        }).ExecuteCommandAsync();
        var view = EntityPermission.For(nameof(UserOrganizationAuthorizationTests.StoredOrder), "View");
        var save = EntityPermission.For(nameof(UserOrganizationAuthorizationTests.StoredOrder), "Save");
        var delete = EntityPermission.For(nameof(UserOrganizationAuthorizationTests.StoredOrder), "Delete");
        var writer = await SeedRoleAsync("writer", view, save, delete);
        var reader = await SeedRoleAsync("reader", view);
        var g1 = await SeedGroupAsync("writers", "A");
        var g2 = await SeedGroupAsync("readers", "A");
        await Db.Insertable(new[] { new SysUserGroupMember { Id = NewId(), GroupId = g1, UserId = user }, new SysUserGroupMember { Id = NewId(), GroupId = g2, UserId = user } }).ExecuteCommandAsync();
        await Db.Insertable(new[] { new SysUserGroupRole { Id = NewId(), GroupId = g1, RoleId = writer }, new SysUserGroupRole { Id = NewId(), GroupId = g2, RoleId = reader } }).ExecuteCommandAsync();
        await Db.Insertable(new[] { new SysUserGroupScope { Id = NewId(), GroupId = g1, NodeCode = "A1" }, new SysUserGroupScope { Id = NewId(), GroupId = g2, NodeCode = "A2" } }).ExecuteCommandAsync();
        var current = SessionFor("scoped", "A");
        var scope = new OrganizationDataScope(Db, current);
        Assert.Equal(new[] { "A1", "A2" }, (await scope.GetNodeCodesAsync(view)).Order());
        Assert.Equal(new[] { "A1" }, await scope.GetNodeCodesAsync(save));
        Assert.Empty(await scope.GetNodeCodesAsync("CMD.Missing.Resource.Approve"));
        Db.CodeFirst.InitTables<UserOrganizationAuthorizationTests.StoredOrder>();
        var first = new UserOrganizationAuthorizationTests.StoredOrder { Id = NewId(), OrgId = "A", NodeCode = "A1" };
        var second = new UserOrganizationAuthorizationTests.StoredOrder { Id = NewId(), OrgId = "A", NodeCode = "A2" };
        await Db.Insertable(new[] { first, second }).ExecuteCommandAsync();
        using var services = new ServiceCollection().AddSingleton<ICurrentUserService>(current)
            .AddSingleton<IOrganizationDataScope>(scope).AddRowScopeServices().BuildServiceProvider();
        var repo = new SqlSugarRepository<UserOrganizationAuthorizationTests.StoredOrder>(Db, current, services);
        Assert.Equal(2, (await repo.GetListAsync()).Count);
        await Assert.ThrowsAnyAsync<Exception>(() => repo.DeleteAsync(second));
        first.NodeCode = "A2";
        await Assert.ThrowsAnyAsync<Exception>(() => repo.UpdateAsync(first));
        Assert.Equal("A1", (await Db.Queryable<UserOrganizationAuthorizationTests.StoredOrder>().InSingleAsync(first.Id)).NodeCode);
        Assert.Equal(2, (await repo.GetListAsync()).Count); // async operation context restored after a rejected write
        await Db.Deleteable<SysUserGroupMember>().Where(x => x.GroupId == g1 && x.UserId == user).ExecuteCommandAsync();
        Assert.Empty(await scope.GetNodeCodesAsync(save));
        Assert.Equal(new[] { "A2" }, await scope.GetNodeCodesAsync(view));
        current.OrgId = "B";
        Assert.Empty(await scope.GetNodeCodesAsync(view));
    }
}

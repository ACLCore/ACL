using ACL.SharedEntities;
using ACLPlugins.Data;
namespace ACLPlugins.Core.Rbac.Tests;
public class UserGroupOrganizationChangeTests : RbacTestBase
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinkedGroup_RejectsOrganizationChange(bool member)
    {
        var id = await SeedGroupAsync("linked", "A");
        await SeedGroupAsync("target", "B");
        if (member)
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = id, UserId = NewId() }).ExecuteCommandAsync();
        else
            await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = id, RoleId = NewId() }).ExecuteCommandAsync();
        var group = await Db.Queryable<SysUserGroup>().InSingleAsync(id);
        group.OrgId = "B";
        var error = await Assert.ThrowsAsync<ACLPlugins.Abstractions.Routing.InvalidRequestException>(
            () => SysUserGroupRules.OnSavingAsync(group, DataAction.Update, Services));
        Assert.Contains("用户成员或组角色", error.Message);
        Assert.Equal("A", (await Db.Queryable<SysUserGroup>().InSingleAsync(id)).OrgId);
    }
    [Fact]
    public async Task EmptyGroup_CanChangeOrganization_AndDropsOldScope()
    {
        var id = await SeedGroupAsync("empty", "A");
        await SeedGroupAsync("target", "B");
        await Db.Insertable(new SysUserGroupScope { Id = NewId(), GroupId = id, NodeCode = "A1" }).ExecuteCommandAsync();
        var group = await Db.Queryable<SysUserGroup>().InSingleAsync(id);
        group.OrgId = "B";
        await SysUserGroupRules.OnSavingAsync(group, DataAction.Update, Services);
        Assert.False(await Db.Queryable<SysUserGroupScope>().AnyAsync(x => x.GroupId == id));
    }
}

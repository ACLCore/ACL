using ACL.SharedEntities;

namespace ACLPlugins.Core.Rbac.Tests;

public class UserGroupListQueryTests : RbacTestBase
{
    [Fact]
    public async Task ScopeNames_AreLimitedToRequestedGroups_SortedAndExcludeDeletedRows()
    {
        var group = await SeedGroupAsync("scope_names", "A");
        var empty = await SeedGroupAsync("scope_empty", "A");
        var other = await SeedGroupAsync("scope_other", "B");
        await Db.Insertable(new[]
        {
            new SysOrg { Id = NewId(), OrgCode = "A1", OrgName = "一车间", IsEnabled = true },
            new SysOrg { Id = NewId(), OrgCode = "A2", OrgName = "二车间", IsEnabled = true },
            new SysOrg { Id = NewId(), OrgCode = "REMOVED", OrgName = "已删除节点", IsDeleted = true }
        }).ExecuteCommandAsync();
        await Db.Insertable(new[]
        {
            new SysUserGroupScope { Id = NewId(), GroupId = group, NodeCode = "A" },
            new SysUserGroupScope { Id = NewId(), GroupId = group, NodeCode = "A2" },
            new SysUserGroupScope { Id = NewId(), GroupId = group, NodeCode = "A1" },
            new SysUserGroupScope { Id = NewId(), GroupId = group, NodeCode = "REMOVED" },
            new SysUserGroupScope { Id = NewId(), GroupId = group, NodeCode = "DELETED", IsDeleted = true },
            new SysUserGroupScope { Id = NewId(), GroupId = other, NodeCode = "B" }
        }).ExecuteCommandAsync();

        var names = await Groups.LoadScopeNamesAsync(new[] { group, empty, group });

        Assert.Equal("一车间，二车间，REMOVED", Assert.Single(names).Value.Names);
        Assert.Equal("A1,A2,REMOVED", names[group].Codes);
        Assert.True(names.ContainsKey(group));
        Assert.Empty(await Groups.LoadScopeNamesAsync(Array.Empty<long>()));
    }
}

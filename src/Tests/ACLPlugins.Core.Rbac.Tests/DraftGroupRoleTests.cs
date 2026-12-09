using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data.Operations;
using ACLPlugins.Security;
using ACLPlugins.Tests;
using ACLPlugins.UI.Definition.DataSources;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac.Tests;

public class DraftGroupRoleTests : RbacTestBase
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    public async Task DraftLookup_SelectsEnabledRoles_AndSavesWithNewGroup(string? groupId)
    {
        await SeedUserAsync("draft-member");
        var role = await SeedRoleAsync("R_DRAFT");
        var disabled = await SeedRoleAsync("R_DRAFT_DISABLED");
        await Db.Updateable<SysRole>().SetColumns(r => r.IsEnabled == false).Where(r => r.Id == disabled).ExecuteCommandAsync();
        var request = new DataSourceRequest { Keyword = "R_DRAFT", PageIndex = 1, PageSize = 20 };
        if (!string.IsNullOrWhiteSpace(groupId)) request.Parameters["groupId"] = JsonSerializer.SerializeToElement(groupId);

        var page = await QueryAsync("UserGroup.Roles", request, Services);
        Assert.Equal(role, Assert.Single(page.Items.Select(item => (RoleCandidate)item.Data)).Id);
        Assert.Empty(await Db.Queryable<SysUserGroup>().ToListAsync());
        Assert.Empty(await Db.Queryable<SysUserGroupRole>().ToListAsync());

        await new DataOperations(Services).SaveAsync(nameof(SysUserGroup), JsonSerializer.SerializeToElement(new
        {
            Id = 0, GroupCode = "G_DRAFT", GroupName = "新增时分配角色", IsEnabled = true, OrgId = "TEST",
            __editedChildren = new[] { "Roles" },
            Roles = new[] { new { RoleId = role } }
        }));
        var group = Assert.Single(await Db.Queryable<SysUserGroup>().ToListAsync());
        var link = Assert.Single(await Db.Queryable<SysUserGroupRole>().ToListAsync());
        Assert.Equal(group.Id, link.GroupId);
        Assert.Equal(role, link.RoleId);
    }

    [Fact]
    public async Task NewGroup_SavesScopeNodesWithTheParent()
    {
        await SeedUserAsync("scope-draft", "A");
        var root = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "A").FirstAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "A1", OrgName = "车间", ParentId = root.Id, IsEnabled = true }).ExecuteCommandAsync();

        await new DataOperations(Services).SaveAsync(nameof(SysUserGroup), JsonSerializer.SerializeToElement(new
        {
            Id = 0,
            GroupCode = "G_SCOPE",
            GroupName = "新增时选范围",
            IsEnabled = true,
            OrgId = "A",
            __editedChildren = new[] { "Scopes" },
            Scopes = new[] { new { NodeCode = "A1" } }
        }));

        var group = Assert.Single(await Db.Queryable<SysUserGroup>().Where(x => x.GroupCode == "G_SCOPE").ToListAsync());
        Assert.Null(typeof(SysUserGroup).GetProperty("ScopeMode"));
        var scope = Assert.Single(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == group.Id).ToListAsync());
        Assert.Equal("A1", scope.NodeCode);
    }

    [Fact]
    public async Task DraftLookup_StillRequiresPermission_AndMembersStillRequireSavedGroup()
    {
        await SeedUserAsync("draft_no_rights");
        using var denied = new ServiceCollection()
            .AddSingleton<ICurrentUserService>(SessionFor("draft_no_rights"))
            .AddSingleton(Groups).BuildServiceProvider();
        var request = new DataSourceRequest();
        await BusinessThrowAssert.ThrowsAsync(() => QueryAsync("UserGroup.Roles", request, denied), "ForbiddenException", "FORBIDDEN");
        await BusinessThrowAssert.ThrowsAsync(() => QueryAsync("UserGroup.Members", request, Services), "InvalidRequestException", "INVALID_REQUEST");
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("invalid")]
    public async Task DraftLookup_RejectsInvalidIds(string groupId)
    {
        var request = new DataSourceRequest { Parameters = new() { ["groupId"] = JsonSerializer.SerializeToElement(groupId) } };
        await BusinessThrowAssert.ThrowsAsync(() => QueryAsync("UserGroup.Roles", request, Services), "InvalidRequestException", "INVALID_REQUEST");
    }
    private static Task<DataSourceResponse> QueryAsync(string key, DataSourceRequest request, IServiceProvider services)
        => new DataSourceExecutor(new DataSourceRegistry([new GroupRoleDataSource(), new GroupMemberDataSource()]), services).QueryAsync(key, request);

}

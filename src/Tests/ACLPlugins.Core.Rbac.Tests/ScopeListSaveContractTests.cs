using System.Text.Json;
using System.Text.Json.Nodes;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Data.Operations;

namespace ACLPlugins.Core.Rbac.Tests;

public class ScopeListSaveContractTests : RbacTestBase
{
    // Only explicitly edited collections participate in reconciliation. List snapshots
    // may include unloaded empty arrays; these must not delete unrelated relations.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnmarkedListCollections_ArePreservedDuringScopeOnlySave(bool submitUnloadedCollections)
    {
        var user = await SeedUserAsync("scope-save-member");
        var role = await SeedRoleAsync("scope-save-role", ViewA);
        var group = await SeedGroupAsync("scope-save-group");
        await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = group, UserId = user,
            MemberType = UserGroupMemberType.Member }).ExecuteCommandAsync();
        await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = group, RoleId = role }).ExecuteCommandAsync();
        var root = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "TEST").FirstAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "TEST_NODE", OrgName = "车间", ParentId = root.Id, IsEnabled = true }).ExecuteCommandAsync();
        var gateway = new DataOperations(Services);
        var page = await gateway.GetAllPagedAsync(nameof(SysUserGroup), $"Id eq {group}");
        var listRecord = Assert.Single(page.Items);
        var payload = JsonSerializer.SerializeToNode(listRecord, AclJsonDefaults.Options)!.AsObject();
        // Confirm these arrays come from the actual list response, despite nonempty database relations.
        Assert.Empty(payload["members"]!.AsArray());
        Assert.Empty(payload["roles"]!.AsArray());
        Assert.Single(await MemberIdsAsync(group));
        Assert.Single(await Db.Queryable<SysUserGroupRole>().Where(x => x.GroupId == group).ToListAsync());
        if (!submitUnloadedCollections)
        {
            payload.Remove("members");
            payload.Remove("roles");
        }
        payload["scopes"] = new JsonArray(new JsonObject { ["nodeCode"] = "TEST_NODE" });
        payload["__editedChildren"] = new JsonArray("Scopes");
        await gateway.SaveAsync(nameof(SysUserGroup), JsonSerializer.SerializeToElement(payload));
        Assert.Single(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == group).ToListAsync());
        const int expectedRelations = 1;
        Assert.Equal(expectedRelations, (await MemberIdsAsync(group)).Count);
        Assert.Equal(expectedRelations, await Db.Queryable<SysUserGroupRole>().Where(x => x.GroupId == group).CountAsync());
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AggregateBatch_CommitsTogetherAndPreservesUnsubmittedAssociations(bool failSecond)
    {
        var user = await SeedUserAsync("batch-scope-member");
        var role = await SeedRoleAsync("batch-scope-role", ViewA);
        var first = await SeedGroupAsync("batch-scope-first");
        var second = await SeedGroupAsync("batch-scope-second");
        await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = first, UserId = user,
            MemberType = UserGroupMemberType.Member }).ExecuteCommandAsync();
        await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = first, RoleId = role }).ExecuteCommandAsync();
        var root = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "TEST").FirstAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "TEST_NODE", OrgName = "车间", ParentId = root.Id, IsEnabled = true }).ExecuteCommandAsync();
        var gateway = new DataOperations(Services);
        var one = await ScopeRowAsync(gateway, first, "TEST_NODE");
        var two = await ScopeRowAsync(gateway, second, failSecond ? "MISSING" : "TEST_NODE");
        var payload = JsonSerializer.SerializeToElement(new JsonObject { ["updates"] = new JsonArray(one, two) });
        if (failSecond)
            await Assert.ThrowsAnyAsync<Exception>(() => gateway.BatchSavePayloadAsync(nameof(SysUserGroup), payload));
        else
            Assert.True(await gateway.BatchSavePayloadAsync(nameof(SysUserGroup), payload));
        Assert.Equal(failSecond ? 0 : 2, await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == first || x.GroupId == second).CountAsync());
        Assert.Single(await MemberIdsAsync(first));
        Assert.Single(await Db.Queryable<SysUserGroupRole>().Where(x => x.GroupId == first).ToListAsync());
        if (!failSecond)
        {
            var clear = await ScopeRowAsync(gateway, first, null);
            await gateway.BatchSavePayloadAsync(nameof(SysUserGroup), JsonSerializer.SerializeToElement(
                new JsonObject { ["updates"] = new JsonArray(clear) }));
            Assert.Empty(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == first).ToListAsync());
            Assert.Single(await MemberIdsAsync(first));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SingleAndBatch_UseTheSameExplicitChildEditContract(bool batch)
    {
        var user = await SeedUserAsync("shared-child-edit-member");
        var role = await SeedRoleAsync("shared-child-edit-role", ViewA);
        var group = await SeedGroupAsync("shared-child-edit-group");
        await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = group, UserId = user,
            MemberType = UserGroupMemberType.Member }).ExecuteCommandAsync();
        await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = group, RoleId = role }).ExecuteCommandAsync();
        var root = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "TEST").FirstAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "TEST_NODE", OrgName = "车间", ParentId = root.Id, IsEnabled = true }).ExecuteCommandAsync();
        var gateway = new DataOperations(Services);
        var row = await ScopeRowAsync(gateway, group, "TEST_NODE");
        row["members"] = new JsonArray();
        row["roles"] = new JsonArray();
        if (batch)
            await gateway.BatchSavePayloadAsync(nameof(SysUserGroup), JsonSerializer.SerializeToElement(
                new JsonObject { ["updates"] = new JsonArray(row) }));
        else
            await gateway.SaveAsync(nameof(SysUserGroup), JsonSerializer.SerializeToElement(row));
        Assert.Single(await MemberIdsAsync(group));
        Assert.Single(await Db.Queryable<SysUserGroupRole>().Where(x => x.GroupId == group).ToListAsync());
        Assert.Single(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == group).ToListAsync());
    }

    private static async Task<JsonObject> ScopeRowAsync(DataOperations gateway, long id, string? code)
    {
        var page = await gateway.GetAllPagedAsync(nameof(SysUserGroup), $"Id eq {id}");
        var row = JsonSerializer.SerializeToNode(Assert.Single(page.Items), AclJsonDefaults.Options)!.AsObject();
        row.Remove("members");
        row.Remove("roles");
        row["scopes"] = code == null ? new JsonArray() : new JsonArray(new JsonObject { ["nodeCode"] = code });
        row["__editedChildren"] = new JsonArray("Scopes");
        return row;
    }

}

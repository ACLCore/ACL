using System.Text.Json;
using System.Text.Json.Nodes;
using ACLPlugins.Abstractions.Json;
using ACL.SharedEntities;
using ACLPlugins.Data.Operations;

namespace ACLPlugins.Core.Rbac.Tests;

public class BatchScopeSaveTests : RbacTestBase
{
    private async Task SeedScopeNodeAsync()
    {
        var root = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "TEST").FirstAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "TEST_NODE", OrgName = "车间",
            ParentId = root.Id, IsEnabled = true }).ExecuteCommandAsync();
    }

    private Task<bool> SaveBatch(object payload)
    {
        var json = JsonSerializer.SerializeToNode(payload)!.AsObject();
        foreach (var name in new[] { "Inserts", "Updates" })
            if (json[name] is JsonArray rows)
                foreach (var row in rows)
                    if (row is JsonObject item && item.ContainsKey("Scopes"))
                        item["__editedChildren"] = new JsonArray("Scopes");
        return new DataOperations(Services).BatchSavePayloadAsync(nameof(SysUserGroup), JsonSerializer.SerializeToElement(json));
    }

    [Fact]
    public async Task ScopeEdits_PreserveOtherRelations_AndDistinguishOmittedFromEmpty()
    {
        var user = await SeedUserAsync("batch-scope-member");
        var role = await SeedRoleAsync("batch-scope-role", ViewA);
        var group = await SeedGroupAsync("batch-scope-group");
        await SeedScopeNodeAsync();
        await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = group, UserId = user,
            MemberType = UserGroupMemberType.Member }).ExecuteCommandAsync();
        await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = group, RoleId = role }).ExecuteCommandAsync();
        await SaveBatch(new { Updates = new[] { new { Id = group, ETag = (await Db.Queryable<SysUserGroup>().InSingleAsync(group)).ETag, OrgId = "TEST", GroupCode = "batch-scope-group",
            GroupName = "Selected", Scopes = new[] { new { NodeCode = "TEST_NODE" } } } } });
        Assert.Single(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == group).ToListAsync());
        await SaveBatch(new { Updates = new[] { new { Id = group, ETag = (await Db.Queryable<SysUserGroup>().InSingleAsync(group)).ETag, OrgId = "TEST", GroupCode = "batch-scope-group",
            GroupName = "Scalar only" } } });
        Assert.Single(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == group).ToListAsync());
        await SaveBatch(new { Updates = new[] { new { Id = group, ETag = (await Db.Queryable<SysUserGroup>().InSingleAsync(group)).ETag, OrgId = "TEST", GroupCode = "batch-scope-group",
            GroupName = "Cleared", Scopes = Array.Empty<object>() } } });
        Assert.Empty(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == group).ToListAsync());
        Assert.Equal(new[] { user }, await MemberIdsAsync(group));
        Assert.Equal(role, Assert.Single(await Db.Queryable<SysUserGroupRole>().Where(x => x.GroupId == group).ToListAsync()).RoleId);
    }

    [Fact]
    public async Task InvalidSecondScope_RollsBackBothParentsAndFirstScopeReplacement()
    {
        var first = await SeedGroupAsync("batch-first");
        var second = await SeedGroupAsync("batch-second");
        var root = await Db.Queryable<SysOrg>().Where(x => x.OrgCode == "TEST").FirstAsync();
        await Db.Insertable(new SysOrg { Id = NewId(), OrgCode = "TEST1", OrgName = "TEST1", ParentId = root.Id, IsEnabled = true }).ExecuteCommandAsync();
        await Db.Insertable(new[] {
            new SysUserGroupScope { Id = NewId(), GroupId = first, NodeCode = "TEST" },
            new SysUserGroupScope { Id = NewId(), GroupId = second, NodeCode = "TEST" }
        }).ExecuteCommandAsync();
        var error = await Assert.ThrowsAnyAsync<Exception>(() => SaveBatch(new { Updates = new[] {
            new { Id = first, OrgId = "TEST", GroupCode = "batch-first", GroupName = "Changed first", Scopes = new[] { new { NodeCode = "TEST1" } } },
            new { Id = second, OrgId = "TEST", GroupCode = "batch-second", GroupName = "Changed second", Scopes = new[] { new { NodeCode = "FOREIGN" } } }
        } }));
        Assert.Contains("本组织", error.Message);
        Assert.Equal("batch-first", (await Db.Queryable<SysUserGroup>().InSingleAsync(first)).GroupName);
        Assert.Equal("batch-second", (await Db.Queryable<SysUserGroup>().InSingleAsync(second)).GroupName);
        Assert.Equal("TEST", Assert.Single(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == first).ToListAsync()).NodeCode);
        Assert.Equal("TEST", Assert.Single(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == second).ToListAsync()).NodeCode);
    }

    [Fact]
    public async Task LaterDeleteFailure_RollsBackNewRootAndChildren_AndRetryCreatesOnlyOne()
    {
        await SeedGroupAsync("ensure-org");
        await SeedScopeNodeAsync();
        var insert = new { GroupCode = "batch-new", GroupName = "New", OrgId = "TEST", IsEnabled = true,
            Scopes = new[] { new { NodeCode = "TEST_NODE" } } };
        await Assert.ThrowsAnyAsync<Exception>(() => SaveBatch(new { Inserts = new[] { insert }, Deletes = new[] { new { Id = NewId() } } }));
        Assert.Empty(await Db.Queryable<SysUserGroup>().Where(x => x.GroupCode == "batch-new").ToListAsync());
        Assert.Empty(await Db.Queryable<SysUserGroupScope>().ToListAsync());
        await SaveBatch(new { Inserts = new[] { insert } });
        var group = Assert.Single(await Db.Queryable<SysUserGroup>().Where(x => x.GroupCode == "batch-new").ToListAsync());
        Assert.Equal(group.Id, Assert.Single(await Db.Queryable<SysUserGroupScope>().ToListAsync()).GroupId);
    }

    [Fact]
    public async Task UnmarkedListSnapshot_DoesNotModifyAnyChildCollection()
    {
        var user = await SeedUserAsync("unmarked-member");
        var group = await SeedGroupAsync("unmarked-group");
        await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = group, UserId = user,
            MemberType = UserGroupMemberType.Member }).ExecuteCommandAsync();
        await Db.Insertable(new SysUserGroupScope { Id = NewId(), GroupId = group, NodeCode = "TEST" }).ExecuteCommandAsync();
        var gateway = new DataOperations(Services);
        var row = Assert.Single((await gateway.GetAllPagedAsync(nameof(SysUserGroup), $"Id eq {group}")).Items);
        var json = JsonSerializer.SerializeToNode(row, AclJsonDefaults.Options)!;
        Assert.Empty(json["scopes"]!.AsArray());
        Assert.Empty(json["members"]!.AsArray());
        var payload = new JsonObject { ["updates"] = new JsonArray(json) };
        await gateway.BatchSavePayloadAsync(nameof(SysUserGroup), JsonSerializer.SerializeToElement(payload));
        Assert.Equal(new[] { user }, await MemberIdsAsync(group));
        Assert.Single(await Db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == group).ToListAsync());
    }

}

using ACLPlugins.Tests;
using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Services;

namespace ACLPlugins.Core.Rbac.Tests
{
    /// <summary>用户组必须属于登录组织。已属于其他组织的人不能加入；还没有任何组织的人可以加入，并补上该组的组织。</summary>
    public class OrgScopeTests : RbacTestBase
    {
        [Theory]
        [InlineData(null)] [InlineData("")] [InlineData("   ")]
        public async Task Group_RequiresLoginOrganization(string? orgId)
        {
            var payload = JsonSerializer.SerializeToElement(new { Id = 0, GroupCode = "G_INVALID", GroupName = "无组织", IsEnabled = true, OrgId = orgId });
            await Assert.ThrowsAnyAsync<Exception>(() => new DataOperations(Services).SaveAsync(nameof(SysUserGroup), payload));
            Assert.Empty(await Db.Queryable<SysUserGroup>().ToListAsync());
        }

        [Fact]
        public async Task OrgScopedGroup_RejectsUserNotInThatOrg()
        {
            var insider = await SeedUserAsync("org_insider", "ORG-A");
            var outsider = await SeedUserAsync("org_outsider", "ORG-B");
            var noOrg = await SeedUserAsync("org_none");
            var orgGroup = await SeedGroupAsync("G_ORG_SCOPED", orgId: "ORG-A");

            Assert.Equal(1, await Groups.AddMembersAsync(orgGroup, new[] { insider }));

            var ex = await BusinessThrowAssert.ThrowsAsync(() => Groups.AddMembersAsync(orgGroup, new[] { outsider }), "ForbiddenException", "FORBIDDEN");
            Assert.Equal("用户不属于该组织，不能加入组织级用户组", ex.Message);
            await BusinessThrowAssert.ThrowsAsync(() => Groups.AddMembersAsync(orgGroup, new[] { noOrg }), "ForbiddenException", "FORBIDDEN");

            Assert.Equal(new[] { insider }, await MemberIdsAsync(orgGroup));
            Assert.DoesNotContain(await AuditRowsAsync(RbacAuditChangeType.GroupMember), r => r.SubjectId == outsider || r.SubjectId == noOrg);
        }

        [Fact]
        public async Task OrgScopedGroup_GatewaySave_RejectsUserNotInThatOrg_AndRollsBack()
        {
            var insider = await SeedUserAsync("gw_insider", "ORG-A");
            var outsider = await SeedUserAsync("gw_outsider");
            var payload = JsonSerializer.SerializeToElement(new
            {
                Id = 0,
                GroupCode = "G_GW_ORG",
                GroupName = "网关组织组",
                IsEnabled = true,
                OrgId = "ORG-A",
                __editedChildren = new[] { "Members" },
                Members = new[] { new { UserId = insider }, new { UserId = outsider } }
            });

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DataOperations(Services).SaveAsync(nameof(SysUserGroup), payload));
            Assert.Equal("用户不属于该组织，不能加入组织级用户组", ex.InnerException?.Message ?? ex.Message);

            Assert.Empty(await Db.Queryable<SysUserGroup>().Where(g => g.GroupCode == "G_GW_ORG").ToListAsync());
            Assert.Empty(await Db.Queryable<SysUserGroupMember>().Where(m => m.UserId == insider).ToListAsync());
            Assert.Empty(await AuditRowsAsync(RbacAuditChangeType.GroupMember));
        }

        [Fact]
        public async Task OrgScopedGroup_HostGatewayBatchInsert_RejectsUserNotInThatOrg()
        {
            var outsider = await SeedUserAsync("host_outsider", "ORG-B");
            var groupId = await SeedGroupAsync("G_HOST_ORG", orgId: "ORG-A");
            using var host = CreateHostServices();

            await Assert.ThrowsAnyAsync<Exception>(() => new DataOperations(host).BatchSaveAsync(nameof(SysUserGroupMember), new BatchSaveDto<SysUserGroupMember>
            {
                Inserts = new List<SysUserGroupMember> { new() { GroupId = groupId, UserId = outsider } }
            }));

            Assert.Empty(await MemberIdsAsync(groupId));
        }

        [Fact]
        public async Task GroupOrganization_CannotChangeAfterCreation()
        {
            var id = await SeedGroupAsync("G_MOVE", "ORG-A");
            using var host = CreateHostServices();
            await Assert.ThrowsAnyAsync<Exception>(() => new DataOperations(host).BatchSaveAsync(nameof(SysUserGroup), new BatchSaveDto<SysUserGroup> {
                Updates = new() { new() { Id = id, GroupCode = "G_MOVE", GroupName = "G_MOVE", OrgId = "ORG-B", IsEnabled = true } }
            }));
            Assert.Equal("ORG-A", (await Db.Queryable<SysUserGroup>().InSingleAsync(id)).OrgId);
        }

        [Fact]
        public async Task UnaffiliatedUser_CanJoinOrgGroup_AndGainsThatOrganizationAsDefault()
        {
            var bare = NewId();
            await Db.Insertable(new SysUser { Id = bare, UserCode = "bare_member", UserName = "bare_member", IsEnabled = true }).ExecuteCommandAsync();
            var groupId = await SeedGroupAsync("G_BARE", orgId: "ORG-A");

            Assert.Equal(1, await Groups.AddMembersAsync(groupId, new[] { bare }));

            Assert.Equal(new[] { bare }, await MemberIdsAsync(groupId));
            var org = Assert.Single(await Db.Queryable<SysUserOrg>().Where(x => x.UserId == bare && !x.IsDeleted).ToListAsync());
            Assert.Equal("ORG-A", org.OrgId);
            Assert.True(org.IsDefault);
            Assert.False(org.IsOrgAdmin);
        }

        [Fact]
        public async Task UnaffiliatedUser_BatchJoin_GainsOrganization_WhileOutsiderIsStillRejected()
        {
            var bare = NewId();
            await Db.Insertable(new SysUser { Id = bare, UserCode = "bare_batch", UserName = "bare_batch", IsEnabled = true }).ExecuteCommandAsync();
            var outsider = await SeedUserAsync("batch_out", "ORG-B");
            var groupId = await SeedGroupAsync("G_BARE_BATCH", orgId: "ORG-A");

            var result = await Groups.AddMembersBatchAsync(groupId, new[] { bare, outsider });

            Assert.Equal(bare, Assert.Single(result.Added).Id);
            Assert.Equal("不属于该用户组的组织", Assert.Single(result.Rejected).Reason);
            Assert.Equal(new[] { bare }, await MemberIdsAsync(groupId));
            Assert.Equal("ORG-A", (await Db.Queryable<SysUserOrg>().FirstAsync(x => x.UserId == bare)).OrgId);
            Assert.DoesNotContain("ORG-A", await Db.Queryable<SysUserOrg>().Where(x => x.UserId == outsider).Select(x => x.OrgId).ToListAsync());
        }

        [Fact]
        public async Task MemberCandidates_IncludeUnaffiliatedUsers_AndExcludeOtherOrganizations()
        {
            var bare = NewId();
            await Db.Insertable(new SysUser { Id = bare, UserCode = "bare_pick", UserName = "bare_pick", IsEnabled = true }).ExecuteCommandAsync();
            var insider = await SeedUserAsync("pick_in", "ORG-A");
            var outsider = await SeedUserAsync("pick_out", "ORG-B");
            var groupId = await SeedGroupAsync("G_PICK", orgId: "ORG-A");

            var ids = (await Groups.SearchMemberCandidatesAsync(groupId, null, 1, 200)).Items
                .Select(item => (long)((dynamic)item).Id).ToList();

            Assert.Contains(bare, ids);
            Assert.Contains(insider, ids);
            Assert.DoesNotContain(outsider, ids);
        }
    }
}

using ACLPlugins.Tests;
using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.DataSources;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac.Tests
{
    /// <summary>用户组规模改版：列表筛选与统计、选人候选、批量加成员 / 分配角色、反查、组内搜索、审计名称。</summary>
    public class GroupScaleTests : RbacTestBase
    {
        private const string MemberAdd = "CMD.Core.Rbac.SysUserGroupMember.Add";

        [Theory]
        [InlineData("OrgId equal 'ORG-A'")]
        [InlineData("OrgId eq 'ORG-A'")]
        public async Task GroupList_OrgFilterFromQueryBar_ReturnsOnlyThatOrg(string filter)
        {
            await SeedGroupAsync("G_A1", orgId: "ORG-A");
            await SeedGroupAsync("G_A2", orgId: "ORG-A");
            await SeedGroupAsync("G_B1", orgId: "ORG-B");
            await SeedGroupAsync("G_PLATFORM");

            var page = await new DataOperations(Services).GetAllPagedAsync(nameof(SysUserGroup), filter, pageSize: 50);

            Assert.Equal(2, page.Total);
            Assert.Equal(new[] { "G_A1", "G_A2" }, page.Items.Cast<SysUserGroup>().Select(g => g.GroupCode).OrderBy(c => c));
        }

        [Fact]
        public async Task GroupList_EnabledFilterFromQueryBar_Works()
        {
            await SeedGroupAsync("G_ON");
            await SeedGroupAsync("G_OFF", enabled: false);

            var page = await new DataOperations(Services).GetAllPagedAsync(nameof(SysUserGroup), "IsEnabled eq 'false'");

            Assert.Equal("G_OFF", Assert.Single(page.Items.Cast<SysUserGroup>()).GroupCode);
        }

        [Fact]
        public async Task GroupList_ShowsMemberAndRoleCounts()
        {
            var big = await SeedGroupAsync("G_BIG");
            var empty = await SeedGroupAsync("G_EMPTY");
            var users = new List<long>();
            for (var i = 0; i < 5; i++) users.Add(await SeedUserAsync($"count_u{i}"));
            var r1 = await SeedRoleAsync("R_COUNT_1");
            var r2 = await SeedRoleAsync("R_COUNT_2");
            await Groups.AddMembersAsync(big, users);
            await Groups.AssignRolesAsync(big, new[] { r1, r2 });

            var page = await new DataOperations(Services).GetAllPagedAsync(nameof(SysUserGroup), pageSize: 50);
            var byCode = page.Items.Cast<SysUserGroup>().ToDictionary(g => g.GroupCode);

            Assert.Equal((5, 2), (byCode["G_BIG"].MemberCount, byCode["G_BIG"].RoleCount));
            Assert.Equal((0, 0), (byCode["G_EMPTY"].MemberCount, byCode["G_EMPTY"].RoleCount));

            // 列表接口真的把统计输出给前端
            var json = JsonSerializer.Serialize(page, AclJsonDefaults.Options);
            Assert.Contains("\"memberCount\":5", json);
            Assert.Contains("\"roleCount\":2", json);

            var counts = await Groups.CountMembersAndRolesAsync(new[] { big, empty });
            Assert.Equal((5, 2, 0), counts[big]);
            Assert.Equal((0, 0, 0), counts[empty]);
        }

        [Fact]
        public async Task MemberCandidates_OrgGroup_ListsEnabledOrgUsers_IncludingExistingMembers()
        {
            var groupId = await SeedGroupAsync("G_PICK", orgId: "ORG-A");
            var inOrg = await SeedUserAsync("pick_a1", "ORG-A");
            var alsoInOrg = await SeedUserAsync("pick_a2", "ORG-A", "ORG-C");
            var member = await SeedUserAsync("pick_a3", "ORG-A");
            await SeedUserAsync("pick_b1", "ORG-B");
            await SeedUserAsync("pick_none");
            var disabled = await SeedUserAsync("pick_a4", "ORG-A");
            await Db.Updateable<SysUser>().SetColumns(u => u.IsEnabled == false).Where(u => u.Id == disabled).ExecuteCommandAsync();
            await Groups.AddMembersAsync(groupId, new[] { member });

            var page = await Groups.SearchMemberCandidatesAsync(groupId, null, 1, 20);

            var items = page.Items.Cast<MemberCandidate>().ToList();
            Assert.Equal(new[] { inOrg, alsoInOrg, member }, items.Select(c => c.Id));
            Assert.Equal(3, page.Total);
            Assert.Equal("ORG-A、ORG-C", items.Single(c => c.Id == alsoInOrg).OrgIds);

            var searched = await Groups.SearchMemberCandidatesAsync(groupId, "a2", 1, 20);
            Assert.Equal(alsoInOrg, Assert.Single(searched.Items.Cast<MemberCandidate>()).Id);
        }

        [Fact]
        public async Task MemberCandidates_OrganizationGroup_IncludesExistingMembers_WithPaging()
        {
            var groupId = await SeedGroupAsync("G_PICK_ALL");
            for (var i = 0; i < 25; i++) await SeedUserAsync($"all_{i:00}", "TEST");
            var member = await Db.Queryable<SysUser>().Where(u => u.UserCode == "all_00").Select(u => u.Id).FirstAsync();
            await Groups.AddMembersAsync(groupId, new[] { member });

            var first = await Groups.SearchMemberCandidatesAsync(groupId, null, 1, 20);
            var second = await Groups.SearchMemberCandidatesAsync(groupId, null, 2, 20);

            Assert.Equal(25, first.Total);
            Assert.Equal(20, first.Items.Count);
            Assert.Equal(5, second.Items.Count);
            var all = first.Items.Concat(second.Items).Cast<MemberCandidate>().Select(c => c.UserCode).ToList();
            Assert.Contains("all_00", all);
            Assert.Equal(all.Distinct().Count(), all.Count);
        }

        [Fact]
        public async Task CandidateLookup_RequiresMaintainPermission_AndReadsGroupFromContext()
        {
            var groupId = await SeedGroupAsync("G_LOOKUP", orgId: "ORG-A");
            var candidate = await SeedUserAsync("lookup_a1", "ORG-A");
            await SeedUserAsync("lookup_b1", "ORG-B");
            var lookupPermission = new GroupMemberDataSource().PermissionCode;
            var managerRole = await SeedRoleAsync("R_GROUP_MANAGER", MemberAdd, lookupPermission);
            var manager = await SeedUserAsync("group_manager");
            await AssignDirectRoleAsync(manager, managerRole);
            await SeedUserAsync("no_rights");
            var registry = new DataSourceRegistry([new GroupMemberDataSource()]);
            var request = new DataSourceRequest { PageIndex = 1, PageSize = 20, Parameters = new() { ["groupId"] = JsonSerializer.SerializeToElement(groupId) } };

            using var denied = LookupProvider(SessionFor("no_rights"));
            await BusinessThrowAssert.ThrowsAsync(() => new DataSourceExecutor(registry, denied).QueryAsync("UserGroup.Members", request), "ForbiddenException", "FORBIDDEN");

            using var allowed = LookupProvider(SessionFor("group_manager"));
            var page = await new DataSourceExecutor(registry, allowed).QueryAsync("UserGroup.Members", request);
            Assert.Equal(candidate, Assert.Single(page.Items.Select(item => (MemberCandidate)item.Data)).Id);

            var noGroup = new DataSourceRequest { PageIndex = 1, PageSize = 20 };
            await BusinessThrowAssert.ThrowsAsync(() => new DataSourceExecutor(registry, allowed).QueryAsync("UserGroup.Members", noGroup), "InvalidRequestException", "INVALID_REQUEST");
        }

        [Fact]
        public async Task AddMembersBatch_ExplainsEachRejectedUser_AndAddsTheRestInOneAuditedBatch()
        {
            var roleId = await SeedRoleAsync("R_BATCH_MEMBER", ViewB);
            await SetRoleOrganizationsAsync(roleId, "ORG-A");
            var groupId = await SeedGroupAsync("G_BATCH", orgId: "ORG-A");
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            var a1 = await SeedUserAsync("E001", "ORG-A");
            var a2 = await SeedUserAsync("E002", "ORG-A");
            var picked = await SeedUserAsync("E009", "ORG-A");
            var outsider = await SeedUserAsync("E003", "ORG-B");
            var disabled = await SeedUserAsync("E004", "ORG-A");
            await Db.Updateable<SysUser>().SetColumns(u => u.IsEnabled == false).Where(u => u.Id == disabled).ExecuteCommandAsync();
            var already = await SeedUserAsync("E005", "ORG-A");
            await Groups.AddMembersAsync(groupId, new[] { already });

            var session = SessionFor("E001");
            Assert.Empty(await session.GetGrantedPermissionsAsync());
            var auditBefore = (await AuditRowsAsync(RbacAuditChangeType.GroupMember)).Count;

            var result = await Groups.AddMembersBatchAsync(
                groupId,
                new[] { picked, a1, a2, outsider, disabled, already, 404L });

            Assert.Equal(new[] { a1, a2, picked }.OrderBy(id => id), result.Added.Select(a => a.Id).OrderBy(id => id));
            Assert.Equal(
                new[] { ("404", "用户不存在"), ("E003", "不属于该用户组的组织"), ("E004", "账号已停用"), ("E005", "已在组内") },
                result.Rejected.Select(r => (r.Input, r.Reason)).OrderBy(r => r.Input));

            Assert.Equal(new[] { a1, a2, already, picked }.OrderBy(id => id), (await MemberIdsAsync(groupId)).OrderBy(id => id));

            var newRows = (await AuditRowsAsync(RbacAuditChangeType.GroupMember)).Skip(auditBefore).ToList();
            Assert.Equal(3, newRows.Count);
            Assert.Single(newRows.Select(r => r.BatchId).Distinct());
            Assert.All(newRows, r => Assert.Equal(RbacAuditOperation.Added, r.Operation));

            Assert.Equal(new[] { ViewB }, await session.GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task AddMembersBatch_WhenEverythingIsRejected_WritesNothing()
        {
            var groupId = await SeedGroupAsync("G_BATCH_NONE", orgId: "ORG-A");
            var outsider = await SeedUserAsync("X001", "ORG-B");
            var result = await Groups.AddMembersBatchAsync(groupId, new[] { outsider, 404L });

            Assert.Empty(result.Added);
            Assert.Equal(2, result.Rejected.Count);
            Assert.Empty(await MemberIdsAsync(groupId));
            Assert.Empty(await AuditRowsAsync(RbacAuditChangeType.GroupMember));
        }

        [Fact]
        public async Task AssignRolesBatch_AddsInOneAuditedBatch_RejectsWithReasons_AndInvalidatesMembers()
        {
            var groupId = await SeedGroupAsync("G_ROLE_BATCH");
            var userId = await SeedUserAsync("role_batch_member");
            await Groups.AddMembersAsync(groupId, new[] { userId });
            var r1 = await SeedRoleAsync("R_BATCH_1", ViewA);
            var r2 = await SeedRoleAsync("R_BATCH_2", ViewB);
            var existing = await SeedRoleAsync("R_BATCH_OLD");
            var off = await SeedRoleAsync("R_BATCH_OFF", AddA);
            await Db.Updateable<SysRole>().SetColumns(r => r.IsEnabled == false).Where(r => r.Id == off).ExecuteCommandAsync();
            await Groups.AssignRolesAsync(groupId, new[] { existing });
            var session = SessionFor("role_batch_member");
            Assert.Empty(await session.GetGrantedPermissionsAsync());
            var auditBefore = (await AuditRowsAsync(RbacAuditChangeType.GroupRole)).Count;

            var result = await Groups.AssignRolesBatchAsync(groupId, new[] { r1, r2, existing, off, 404L });

            Assert.Equal(new[] { "R_BATCH_1", "R_BATCH_2" }, result.Added.Select(a => a.Code).OrderBy(c => c));
            Assert.Equal(
                new[] { ("404", "角色不存在"), ("R_BATCH_OFF", "角色已停用"), ("R_BATCH_OLD", "已分配给该组") },
                result.Rejected.Select(r => (r.Input, r.Reason)).OrderBy(r => r.Input));

            var newRows = (await AuditRowsAsync(RbacAuditChangeType.GroupRole)).Skip(auditBefore).ToList();
            Assert.Equal(new[] { r1, r2 }.OrderBy(id => id), newRows.Select(r => r.SubjectId!.Value).OrderBy(id => id));
            Assert.Single(newRows.Select(r => r.BatchId).Distinct());

            Assert.Equal(new[] { ViewA, ViewB }, (await session.GetGrantedPermissionsAsync()).OrderBy(c => c));
        }

        [Fact]
        public async Task RoleCandidates_ExcludeAssignedAndDisabledRoles()
        {
            var groupId = await SeedGroupAsync("G_ROLE_PICK");
            var assigned = await SeedRoleAsync("R_PICK_ASSIGNED");
            var free = await SeedRoleAsync("R_PICK_FREE");
            var off = await SeedRoleAsync("R_PICK_OFF");
            await Db.Updateable<SysRole>().SetColumns(r => r.IsEnabled == false).Where(r => r.Id == off).ExecuteCommandAsync();
            await Groups.AssignRolesAsync(groupId, new[] { assigned });

            var page = await Groups.SearchRoleCandidatesAsync(groupId, "R_PICK", 1, 20);

            Assert.Equal(free, Assert.Single(page.Items.Cast<RoleCandidate>()).Id);
        }

        [Fact]
        public async Task ReverseQueries_ListGroupsOfUser_AndGroupsCarryingRole()
        {
            var userId = await SeedUserAsync("reverse_user");
            var roleId = await SeedRoleAsync("R_REVERSE");
            var g1 = await SeedGroupAsync("G_REV_1", orgId: "ORG-A");
            var g2 = await SeedGroupAsync("G_REV_2", enabled: false);
            var g3 = await SeedGroupAsync("G_REV_3");
            await Db.Insertable(new SysUserOrg { Id = 880001L, UserId = userId, OrgId = "ORG-A" }).ExecuteCommandAsync();
            await Groups.AddMembersAsync(g1, new[] { userId });
            await Groups.AddMembersAsync(g2, new[] { userId });
            await Groups.AssignRolesAsync(g2, new[] { roleId });
            await Groups.AssignRolesAsync(g3, new[] { roleId });

            var ofUser = await Groups.GetGroupsOfUserAsync(userId);
            Assert.Equal(new[] { "G_REV_1", "G_REV_2" }, ofUser.Select(g => g.GroupCode));
            Assert.Equal("ORG-A", ofUser[0].OrgId);
            Assert.False(ofUser[1].IsEnabled);
            Assert.All(ofUser, g => Assert.Equal(1, g.MemberCount));

            var withRole = await Groups.GetGroupsWithRoleAsync(roleId);
            Assert.Equal(new[] { g2, g3 }, withRole.Select(g => g.GroupId));
        }

        [Fact]
        public async Task MemberList_SearchByNameOrCode_StaysInsideTheGroup()
        {
            var groupId = await SeedGroupAsync("G_SEARCH");
            var other = await SeedGroupAsync("G_SEARCH_OTHER");
            var zhang = await SeedUserAsync("E100");
            var li = await SeedUserAsync("E101");
            var outsider = await SeedUserAsync("E102");
            await RenameUserAsync(zhang, "张三");
            await RenameUserAsync(li, "李四");
            await RenameUserAsync(outsider, "张五");
            await Groups.AddMembersAsync(groupId, new[] { zhang, li });
            await Groups.AddMembersAsync(other, new[] { outsider });
            var gateway = new DataOperations(Services);

            var byName = await gateway.GetAllPagedAsync(nameof(SysUserGroupMember), $"GroupId eq {groupId} and contains(UserName,'张')");
            var member = Assert.Single(byName.Items.Cast<SysUserGroupMember>());
            Assert.Equal((zhang, "E100", "张三"), (member.UserId, member.UserCode, member.UserName));

            var byCode = await gateway.GetAllPagedAsync(nameof(SysUserGroupMember), $"GroupId eq {groupId} and contains(UserName,'E101')");
            Assert.Equal(li, Assert.Single(byCode.Items.Cast<SysUserGroupMember>()).UserId);

            var all = await gateway.GetAllPagedAsync(nameof(SysUserGroupMember), $"GroupId eq {groupId}");
            Assert.Equal(new[] { "E100", "E101" }, all.Items.Cast<SysUserGroupMember>().Select(m => m.UserCode).OrderBy(c => c));
        }

        [Fact]
        public async Task AuditRows_SnapshotNamesWhenWritten()
        {
            var roleId = await SeedRoleAsync("R_NAMED", ViewA);
            var groupId = await SeedGroupAsync("G_NAMED");
            var userId = await SeedUserAsync("E200");
            await Db.Updateable<SysRole>().SetColumns(r => r.RoleName == "质检员").Where(r => r.Id == roleId).ExecuteCommandAsync();
            await Db.Updateable<SysUserGroup>().SetColumns(g => g.GroupName == "一车间").Where(g => g.Id == groupId).ExecuteCommandAsync();
            await RenameUserAsync(userId, "王五");

            await RoleGrants.SaveRoleGrantsAsync(roleId, new[] { ViewA, ViewB });
            await Groups.AssignRolesBatchAsync(groupId, new[] { roleId });
            await Groups.AddMembersBatchAsync(groupId, new[] { userId });

            var grant = Assert.Single(await AuditRowsAsync(RbacAuditChangeType.RolePermission));
            Assert.Equal(("质检员", ViewB), (grant.TargetName, grant.SubjectName));
            var groupRole = Assert.Single(await AuditRowsAsync(RbacAuditChangeType.GroupRole));
            Assert.Equal(("一车间", "质检员", "R_NAMED"), (groupRole.TargetName, groupRole.SubjectName, groupRole.SubjectCode));
            var membership = Assert.Single(await AuditRowsAsync(RbacAuditChangeType.GroupMember));
            Assert.Equal(("一车间", "王五", "E200"), (membership.TargetName, membership.SubjectName, membership.SubjectCode));

            // 快照不随改名变化
            await Db.Updateable<SysUserGroup>().SetColumns(g => g.GroupName == "二车间").Where(g => g.Id == groupId).ExecuteCommandAsync();
            var page = await new DataOperations(Services).GetAllPagedAsync(nameof(SysRbacAuditLog), $"ChangeType eq {(int)RbacAuditChangeType.GroupMember}");
            Assert.Equal("一车间", Assert.Single(page.Items.Cast<SysRbacAuditLog>()).TargetName);
        }

        [Fact]
        public async Task HistoricAuditRows_WithoutNames_AreFilledAtQueryTime_WithoutRewritingThem()
        {
            var roleId = await SeedRoleAsync("R_OLD");
            var groupId = await SeedGroupAsync("G_OLD");
            var userId = await SeedUserAsync("E300");
            await Db.Updateable<SysRole>().SetColumns(r => r.RoleName == "老角色").Where(r => r.Id == roleId).ExecuteCommandAsync();
            await Db.Updateable<SysUserGroup>().SetColumns(g => g.GroupName == "老组").Where(g => g.Id == groupId).ExecuteCommandAsync();
            await RenameUserAsync(userId, "赵六");
            const long batch = 660001L;
            await Db.Insertable(new List<SysRbacAuditLog>
            {
                LegacyRow(770001L, RbacAuditChangeType.RolePermission, roleId, "R_OLD", null, ViewA, batch),
                LegacyRow(770002L, RbacAuditChangeType.GroupRole, groupId, "G_OLD", roleId, "R_OLD", batch),
                LegacyRow(770003L, RbacAuditChangeType.GroupMember, groupId, "G_OLD", userId, "E300", batch)
            }).ExecuteCommandAsync();

            var page = await new DataOperations(Services).GetAllPagedAsync(nameof(SysRbacAuditLog), pageSize: 50);
            var rows = page.Items.Cast<SysRbacAuditLog>().ToDictionary(r => r.ChangeType);

            Assert.Equal(("老角色", ViewA), (rows[RbacAuditChangeType.RolePermission].TargetName, rows[RbacAuditChangeType.RolePermission].SubjectName));
            Assert.Equal(("老组", "老角色"), (rows[RbacAuditChangeType.GroupRole].TargetName, rows[RbacAuditChangeType.GroupRole].SubjectName));
            Assert.Equal(("老组", "赵六"), (rows[RbacAuditChangeType.GroupMember].TargetName, rows[RbacAuditChangeType.GroupMember].SubjectName));

            var stored = await Db.Queryable<SysRbacAuditLog>().ToListAsync();
            Assert.All(stored, r => Assert.True(string.IsNullOrEmpty(r.TargetName) && string.IsNullOrEmpty(r.SubjectName)));
        }

        [Fact]
        public async Task HistoricAuditRows_OfDeletedGroup_StillShowItsName()
        {
            var groupId = await SeedGroupAsync("G_GONE");
            var userId = await SeedUserAsync("E400");
            await Db.Updateable<SysUserGroup>().SetColumns(g => g.GroupName == "已撤销的组").Where(g => g.Id == groupId).ExecuteCommandAsync();
            await RenameUserAsync(userId, "钱七");
            await Db.Insertable(LegacyRow(770010L, RbacAuditChangeType.GroupMember, groupId, "G_GONE", userId, "E400", 660010L)).ExecuteCommandAsync();
            await Db.Updateable<SysUserGroup>().SetColumns(g => g.IsDeleted == true).Where(g => g.Id == groupId).ExecuteCommandAsync();
            await Db.Updateable<SysUser>().SetColumns(u => u.IsDeleted == true).Where(u => u.Id == userId).ExecuteCommandAsync();

            var page = await new DataOperations(Services).GetAllPagedAsync(nameof(SysRbacAuditLog));

            var row = Assert.Single(page.Items.Cast<SysRbacAuditLog>());
            Assert.Equal(("已撤销的组", "钱七"), (row.TargetName, row.SubjectName));
        }

        private ServiceProvider LookupProvider(ICurrentUserService session)
        {
            var services = new ServiceCollection();
            services.AddSingleton(session);
            services.AddSingleton(Groups);
            return services.BuildServiceProvider();
        }

        private Task RenameUserAsync(long userId, string name)
            => Db.Updateable<SysUser>().SetColumns(u => u.UserName == name).Where(u => u.Id == userId).ExecuteCommandAsync();

        private static SysRbacAuditLog LegacyRow(long id, RbacAuditChangeType type, long targetId, string targetCode, long? subjectId, string subjectCode, long batch)
            => new()
            {
                Id = id,
                ChangeType = type,
                Operation = RbacAuditOperation.Added,
                TargetId = targetId,
                TargetCode = targetCode,
                SubjectId = subjectId,
                SubjectCode = subjectCode,
                OperatorId = Operator,
                BatchId = batch,
                OccurredAt = DateTime.UtcNow.AddDays(-30)
            };
    }
}

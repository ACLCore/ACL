using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Commands;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using ACLPlugins.Tests;

namespace ACLPlugins.Core.Rbac.Tests
{
    /// <summary>
    /// 用户组加成员/分配角色，都要走组织管理员的防越权检查。
    /// oa 是 F01 的组织管理员，只有 SMALL 角色；u_in 在 F01，u_out 在 F02。
    /// </summary>
    public class OrgAdminBypassTests : RbacTestBase
    {
        private readonly long _oa, _uIn, _uOut, _uBoth, _sa, _small, _admin;
        private readonly OrgMembershipGuard _guard;

        public OrgAdminBypassTests()
        {
            SeededRoleOrg = "F01";
            Db.Insertable(new SysOrg { Id = 1, OrgCode = "F01", OrgName = "F01", OrgType = OrgType.Plant, IdPath = "/1/", IsEnabled = true, IsLoginOrg = true }).ExecuteCommand();
            Db.Insertable(new SysOrg { Id = 2, OrgCode = "F02", OrgName = "F02", OrgType = OrgType.Plant, IdPath = "/2/", IsEnabled = true, IsLoginOrg = true }).ExecuteCommand();
            _oa = SeedUserAsync("oa").GetAwaiter().GetResult();
            Db.Insertable(new SysUserOrg { Id = NewId(), UserId = _oa, OrgId = "F01", IsDefault = true, IsOrgAdmin = true }).ExecuteCommand();
            _uIn = SeedUserAsync("u_in", "F01").GetAwaiter().GetResult();
            _uOut = SeedUserAsync("u_out", "F02").GetAwaiter().GetResult();
            _uBoth = SeedUserAsync("u_both", "F01", "F02").GetAwaiter().GetResult();
            _sa = SeedUserAsync("sa", "F01").GetAwaiter().GetResult();
            Db.Updateable<SysUser>().SetColumns(u => u.IsAdmin == true).Where(u => u.Id == _sa).ExecuteCommand();
            _small = SeedRoleAsync("SMALL", "CMD.A.View").GetAwaiter().GetResult();
            _admin = SeedRoleAsync("ADMIN_R", true).GetAwaiter().GetResult();
            AssignDirectRoleAsync(_oa, _small).GetAwaiter().GetResult();
            _guard = new OrgMembershipGuard(Db, SessionFor("oa"));
        }

        private new Task<long> SeedGroupAsync(string code, string? orgId = "F01", bool enabled = true)
            => base.SeedGroupAsync(code, orgId, enabled);

        private UserGroupAppService GroupsAsOrgAdmin() => new(
            Db,
            Services.GetRequiredService<IRepository<SysUserGroupMember>>(),
            Services.GetRequiredService<IRepository<SysUserGroupRole>>(),
            Services.GetRequiredService<IRbacAuditWriter>(),
            Services.GetRequiredService<IPermissionCacheInvalidator>(),
            Services.GetRequiredService<IUnitOfWorkManager>(),
            _guard);

        [Fact]
        public async Task Group_RemovalAndDeletion_RejectOtherOrganization_WithoutChangingRows()
        {
            var group = await SeedGroupAsync("G_OTHER", "F02");
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = group, UserId = _uBoth }).ExecuteCommandAsync();
            await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = group, RoleId = _small }).ExecuteCommandAsync();
            var service = GroupsAsOrgAdmin();
            await BusinessThrowAssert.ThrowsAsync(() => service.RemoveMembersAsync(group, new[] { _uBoth }), "ForbiddenException", "FORBIDDEN");
            await BusinessThrowAssert.ThrowsAsync(() => service.RemoveRolesAsync(group, new[] { _small }), "ForbiddenException", "FORBIDDEN");
            await BusinessThrowAssert.ThrowsAsync(() => service.EnsureCanDeleteGroupAsync(group), "ForbiddenException", "FORBIDDEN");
            Assert.Equal(new[] { _uBoth }, await MemberIdsAsync(group));
            Assert.True(Db.Queryable<SysUserGroupRole>().Any(x => x.GroupId == group && x.RoleId == _small));
        }

        [Fact]
        public async Task Group_Removal_AllowsCurrentOrganizationMultiOrganizationMember()
        {
            var group = await SeedGroupAsync("G_REMOVE");
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = group, UserId = _uBoth }).ExecuteCommandAsync();
            await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = group, RoleId = _small }).ExecuteCommandAsync();
            var service = GroupsAsOrgAdmin();
            Assert.Equal(1, await service.RemoveRolesAsync(group, new[] { _small }));
            Assert.Equal(1, await service.RemoveMembersAsync(group, new[] { _uBoth }));
            Assert.Equal(2, Db.Queryable<SysUserOrg>().Count(x => x.UserId == _uBoth && !x.IsDeleted));
        }

        [Fact]
        public async Task Group_AddMember_WhenGroupCarriesRoleBeyondOwnPermissions_IsRejected()
        {
            var g = await SeedGroupAsync("G_ADMIN");
            await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = g, RoleId = _admin }).ExecuteCommandAsync();

            var ex = await BusinessThrowAssert.ThrowsAsync(() => GroupsAsOrgAdmin().AddMembersBatchAsync(g, new[] { _uIn }), "ForbiddenException", "FORBIDDEN");
            Assert.Contains("管理员角色", ex.Message);
            await BusinessThrowAssert.ThrowsAsync(() => GroupsAsOrgAdmin().AddMembersAsync(g, new[] { _uIn }), "ForbiddenException", "FORBIDDEN");
            Assert.Empty(await MemberIdsAsync(g));
        }

        [Fact]
        public async Task Group_AddMembers_RejectsUsersOutsideScope()
        {
            var g = await SeedGroupAsync("G_PLAIN");
            var result = await GroupsAsOrgAdmin().AddMembersBatchAsync(g, new[] { _uIn, _uOut });

            Assert.Equal(new[] { _uIn }, await MemberIdsAsync(g));
            Assert.Contains(result.Rejected, r => r.Input == "u_out" && r.Reason.Contains("组织"));
            await BusinessThrowAssert.ThrowsAsync(() => GroupsAsOrgAdmin().AddMembersAsync(g, new[] { _uOut }), "ForbiddenException", "FORBIDDEN");
        }

        [Fact]
        public async Task Group_AssignRoles_BeyondOwnPermissions_IsRejected()
        {
            var g = await SeedGroupAsync("G_ROLE");
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = g, UserId = _uIn }).ExecuteCommandAsync();

            var result = await GroupsAsOrgAdmin().AssignRolesBatchAsync(g, new[] { _admin, _small });
            Assert.Contains(result.Rejected, r => r.Input == "ADMIN_R" && r.Reason.Contains("权限"));
            Assert.Contains(result.Added, a => a.Id == _small);
        }

        // 多组织成员可以加入当前组织的组；超级管理员、自己仍受保护。
        [Fact]
        public async Task Group_AddMembers_AllowsMultiOrganizationMembers_RejectsAdminsAndSelf()
        {
            var g = await SeedGroupAsync("G_STRICT");
            var result = await GroupsAsOrgAdmin().AddMembersBatchAsync(g, new[] { _uBoth, _sa, _oa, _uIn });

            Assert.Equal(new[] { _uBoth, _uIn }.Order(), (await MemberIdsAsync(g)).Order());
            Assert.Contains(result.Added, r => r.Id == _uBoth);
            Assert.Contains(result.Rejected, r => r.Input == "sa" && r.Reason.Contains("超级管理员"));
            Assert.Contains(result.Rejected, r => r.Input == "oa" && r.Reason.Contains("自己"));
        }

        [Fact]
        public async Task Group_AssignRoles_WithMultiOrganizationMember_AffectsOnlyGroupOrganization()
        {
            var g = await SeedGroupAsync("G_BOTH");
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = g, UserId = _uBoth }).ExecuteCommandAsync();
            await GroupsAsOrgAdmin().AssignRolesBatchAsync(g, new[] { _small });
            Assert.Equal(1, Db.Queryable<SysUserGroupRole>().Count(r => r.GroupId == g));
            Assert.True(await SessionFor("u_both", "F01").HasPermissionAsync("CMD.A.View"));
            Assert.False(await SessionFor("u_both", "F02").HasPermissionAsync("CMD.A.View"));
        }

        [Fact]
        public async Task Group_AssignRoles_WithMemberOutsideScope_IsRejected()
        {
            var g = await SeedGroupAsync("G_MIXED");
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = g, UserId = _uOut }).ExecuteCommandAsync();

            var ex = await BusinessThrowAssert.ThrowsAsync(() => GroupsAsOrgAdmin().AssignRolesBatchAsync(g, new[] { _small }), "ForbiddenException", "FORBIDDEN");
            Assert.Contains("管理范围以外", ex.Message);
            Assert.Equal(0, Db.Queryable<SysUserGroupRole>().Count(r => r.GroupId == g));
        }

        [Fact]
        public async Task DeleteGroup_WithMemberOutsideScope_IsRejected_AndNothingDeleted()
        {
            var g = await SeedGroupAsync("G_MIXED");
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = g, UserId = _uIn }).ExecuteCommandAsync();
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = g, UserId = _uOut }).ExecuteCommandAsync();
            await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = g, RoleId = _small }).ExecuteCommandAsync();

            var ex = await BusinessThrowAssert.ThrowsAsync(() => GroupsAsOrgAdmin().EnsureCanDeleteGroupAsync(g), "ForbiddenException", "FORBIDDEN");
            Assert.Contains("不在你数据范围内", ex.Message);
            Assert.Equal(new[] { _uIn, _uOut }.OrderBy(x => x), (await MemberIdsAsync(g)).OrderBy(x => x));
            Assert.Equal(1, Db.Queryable<SysUserGroupRole>().Count(r => r.GroupId == g));
        }

        [Fact]
        public async Task DeleteGroup_WithOnlyInScopeMembers_IsAllowed_AndUnrestrictedOperatorIsNotLimited()
        {
            var own = await SeedGroupAsync("G_OWN");
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = own, UserId = _uIn }).ExecuteCommandAsync();
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = own, UserId = _uBoth }).ExecuteCommandAsync();
            await GroupsAsOrgAdmin().EnsureCanDeleteGroupAsync(own);

            var mixed = await SeedGroupAsync("G_MIXED_ADMIN");
            await Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = mixed, UserId = _uOut }).ExecuteCommandAsync();
            await Groups.EnsureCanDeleteGroupAsync(mixed);
        }

        // E5：加成员的候选人只列组织管理员能管的人；不受限的操作人候选不变
        [Fact]
        public async Task MemberCandidates_OrgAdmin_SeesOnlyManagedUsers_UnrestrictedSeesAll()
        {
            var g = await SeedGroupAsync("G_CAND");
            static List<long> Ids(PagedResult<object> page) => page.Items.Select(i => ((dynamic)i).Id).Cast<long>().ToList();

            var scoped = await GroupsAsOrgAdmin().SearchMemberCandidatesAsync(g, null, 1, 200);
            var scopedIds = Ids(scoped);
            Assert.Contains(_uIn, scopedIds);
            Assert.Contains(_uBoth, scopedIds);
            Assert.DoesNotContain(_uOut, scopedIds);
            Assert.Equal(scopedIds.Count, scoped.Total);

            var allIds = Ids(await Groups.SearchMemberCandidatesAsync(g, null, 1, 200));
            Assert.DoesNotContain(_uOut, allIds);
            Assert.Contains(_uIn, allIds);
        }

        /// <summary>
        /// 非组织管理员：Lookup 不因 GetManagedUserIdsAsync() 空集合变成 IN ()；
        /// 与 SysUser Lookup / UserAdminRowFilter 一致，平台级组能看到启用用户。
        /// </summary>
        [Fact]
        public async Task MemberCandidates_NonOrgAdmin_DoesNotEmptyIn_SeesEnabledUsers()
        {
            var g = await SeedGroupAsync("G_PLAIN_PICK");
            var session = SessionFor("u_in");
            var guard = new OrgMembershipGuard(Db, session);
            var groups = new UserGroupAppService(
                Db,
                Services.GetRequiredService<IRepository<SysUserGroupMember>>(),
                Services.GetRequiredService<IRepository<SysUserGroupRole>>(),
                Services.GetRequiredService<IRbacAuditWriter>(),
                Services.GetRequiredService<IPermissionCacheInvalidator>(),
                Services.GetRequiredService<IUnitOfWorkManager>(),
                guard,
                session,
                pickScope: new UserPickScope(guard, session));

            var page = await groups.SearchMemberCandidatesAsync(g, null, 1, 200);
            var ids = page.Items.Select(i => ((dynamic)i).Id).Cast<long>().ToList();

            Assert.NotEmpty(ids);
            Assert.Contains(_uIn, ids);
            Assert.DoesNotContain(_uOut, ids);
            Assert.Contains(_oa, ids);
        }

        [Fact]
        public async Task MemberCandidates_OrgScopedGroup_StillFiltersByOrgSubtree()
        {
            var g = await SeedGroupAsync("G_F01", orgId: "F01");
            static List<long> Ids(PagedResult<object> page) => page.Items.Select(i => ((dynamic)i).Id).Cast<long>().ToList();

            var ids = Ids(await Groups.SearchMemberCandidatesAsync(g, null, 1, 200));
            Assert.Contains(_uIn, ids);
            Assert.DoesNotContain(_uOut, ids); // F02 不在 F01 子树
        }
    }
}

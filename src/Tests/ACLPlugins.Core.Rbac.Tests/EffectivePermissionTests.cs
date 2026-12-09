using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac.Tests
{
    /// <summary>有效角色 = 直接角色 ∪ 启用组的角色；有效权限 = 这些角色上 Cmd 码的并集。</summary>
    public class EffectivePermissionTests : RbacTestBase
    {
        [Fact]
        public async Task DirectRoleOnly_GrantsThatRolesCommands()
        {
            var userId = await SeedUserAsync("direct_only");
            var roleId = await SeedRoleAsync("R_DIRECT", ViewA, AddA);
            await AssignDirectRoleAsync(userId, roleId);

            var session = SessionFor("direct_only");

            Assert.True(await session.HasPermissionAsync(ViewA));
            Assert.True(await session.HasPermissionAsync(AddA));
            Assert.False(await session.HasPermissionAsync(ViewB));
            Assert.Equal(new[] { AddA, ViewA }, (await session.GetGrantedPermissionsAsync()).OrderBy(c => c));
        }

        [Fact]
        public async Task GroupRoleOnly_GrantsThatRolesCommands()
        {
            var userId = await SeedUserAsync("group_only");
            var roleId = await SeedRoleAsync("R_GROUP", ViewB);
            var groupId = await SeedGroupAsync("G_ONLY");
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.AddMembersAsync(groupId, new[] { userId });

            var session = SessionFor("group_only");

            Assert.True(await session.HasPermissionAsync(ViewB));
            Assert.False(await session.HasPermissionAsync(ViewA));
            Assert.Equal(new[] { ViewB }, await session.GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task DirectAndGroupRoles_GrantTheUnion()
        {
            var userId = await SeedUserAsync("both_paths");
            var directRole = await SeedRoleAsync("R_BOTH_DIRECT", ViewA);
            var groupRole = await SeedRoleAsync("R_BOTH_GROUP", ViewB, AddA);
            await AssignDirectRoleAsync(userId, directRole);
            var groupId = await SeedGroupAsync("G_BOTH");
            await Groups.AssignRolesAsync(groupId, new[] { groupRole });
            await Groups.AddMembersAsync(groupId, new[] { userId });

            var granted = await SessionFor("both_paths").GetGrantedPermissionsAsync();

            Assert.Equal(new[] { AddA, ViewA, ViewB }, granted.OrderBy(c => c));
        }

        [Fact]
        public async Task DisabledGroup_DoesNotContributeRoles()
        {
            var userId = await SeedUserAsync("in_disabled_group");
            var roleId = await SeedRoleAsync("R_DISABLED_GROUP", ViewB);
            var groupId = await SeedGroupAsync("G_DISABLED", enabled: false);
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.AddMembersAsync(groupId, new[] { userId });

            var session = SessionFor("in_disabled_group");

            Assert.False(await session.HasPermissionAsync(ViewB));
            Assert.Empty(await session.GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task DisabledRoleReachedThroughGroup_DoesNotContribute()
        {
            var userId = await SeedUserAsync("disabled_role_member");
            var roleId = await SeedRoleAsync("R_OFF", ViewB);
            await Db.Updateable<SysRole>().SetColumns(r => r.IsEnabled == false).Where(r => r.Id == roleId).ExecuteCommandAsync();
            var groupId = await SeedGroupAsync("G_WITH_OFF_ROLE");
            await Assert.ThrowsAnyAsync<Exception>(() => Groups.AssignRolesAsync(groupId, new[] { roleId }));
            // 模拟绕过业务服务写入的异常数据，运行时仍不得授予权限。
            await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = groupId, RoleId = roleId }).ExecuteCommandAsync();
            await Groups.AddMembersAsync(groupId, new[] { userId });

            Assert.Empty(await SessionFor("disabled_role_member").GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task AdminRoleViaGroup_DoesNotMakeUserPlatformAdmin()
        {
            var userId = await SeedUserAsync("admin_via_group");
            var adminRole = await SeedRoleAsync("R_GROUP_ADMIN", isAdmin: true);
            var groupId = await SeedGroupAsync("G_ADMINS");
            await Assert.ThrowsAnyAsync<Exception>(() => Groups.AssignRolesAsync(groupId, new[] { adminRole }));
            // 模拟绕过业务服务写入的异常数据，运行时仍不得授予权限。
            await Db.Insertable(new SysUserGroupRole { Id = NewId(), GroupId = groupId, RoleId = adminRole }).ExecuteCommandAsync();
            await Groups.AddMembersAsync(groupId, new[] { userId });

            var session = SessionFor("admin_via_group");

            Assert.False(await session.HasPermissionAsync("CMD.Anything.AtAll.Delete"));
            Assert.DoesNotContain("*", await session.GetGrantedPermissionsAsync());
            Assert.False(await session.IsUnrestrictedAsync());
        }

        [Fact]
        public async Task OrgScopedGroup_GrantsOnlyWithinSessionOrg()
        {
            var userId = await SeedUserAsync("two_orgs", "ORG-A", "ORG-B");
            var roleId = await SeedRoleAsync("R_ORG_A", ViewB);
            await SetRoleOrganizationsAsync(roleId, "ORG-A");
            var groupId = await SeedGroupAsync("G_ORG_A", orgId: "ORG-A");
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.AddMembersAsync(groupId, new[] { userId });

            Assert.False(await SessionFor("two_orgs", orgId: "ORG-B").HasPermissionAsync(ViewB));
            Assert.True(await SessionFor("two_orgs", orgId: "ORG-A").HasPermissionAsync(ViewB));
        }

        [Fact]
        public async Task EffectiveAccessReport_ExplainsRoleSourcesAndListsDisabledGroups()
        {
            var userId = await SeedUserAsync("explained");
            var directRole = await SeedRoleAsync("R_EXPLAIN_DIRECT", ViewA);
            var sharedRole = await SeedRoleAsync("R_EXPLAIN_SHARED", ViewA, ViewB);
            var offRole = await SeedRoleAsync("R_EXPLAIN_OFF_GROUP", AddA);
            await AssignDirectRoleAsync(userId, directRole);
            await AssignDirectRoleAsync(userId, sharedRole);
            var group = await SeedGroupAsync("G_EXPLAIN");
            var offGroup = await SeedGroupAsync("G_EXPLAIN_OFF", enabled: false);
            await Groups.AssignRolesAsync(group, new[] { sharedRole });
            await Groups.AssignRolesAsync(offGroup, new[] { offRole });
            await Groups.AddMembersAsync(group, new[] { userId });
            await Groups.AddMembersAsync(offGroup, new[] { userId });

            var report = await Services.GetRequiredService<IEffectiveAccessService>().GetAsync("explained");

            Assert.NotNull(report);
            Assert.False(report!.IsAdmin);
            Assert.Equal(new[] { "G_EXPLAIN", "G_EXPLAIN_OFF" }, report.Groups.Select(g => g.GroupCode));
            Assert.False(report.Groups.Single(g => g.GroupCode == "G_EXPLAIN_OFF").IsEnabled);

            Assert.Equal(new[] { "R_EXPLAIN_DIRECT", "R_EXPLAIN_SHARED" }, report.Roles.Select(r => r.RoleCode));
            var direct = report.Roles.Single(r => r.RoleCode == "R_EXPLAIN_DIRECT");
            Assert.Equal(new[] { RoleSourceKind.Direct }, direct.Sources.Select(s => s.Kind));
            var shared = report.Roles.Single(r => r.RoleCode == "R_EXPLAIN_SHARED");
            Assert.Equal(new[] { RoleSourceKind.Direct, RoleSourceKind.Group }, shared.Sources.Select(s => s.Kind));
            Assert.Equal("G_EXPLAIN", shared.Sources[1].GroupCode);

            Assert.Equal(new[] { ViewA, ViewB }, report.Permissions.Select(p => p.Code));
            Assert.Equal(new[] { "R_EXPLAIN_DIRECT", "R_EXPLAIN_SHARED" }, report.Permissions.Single(p => p.Code == ViewA).RoleCodes);
        }
    }
}

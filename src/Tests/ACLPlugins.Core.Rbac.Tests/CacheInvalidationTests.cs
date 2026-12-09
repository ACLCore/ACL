using ACL.SharedEntities;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Services;

namespace ACLPlugins.Core.Rbac.Tests
{
    /// <summary>
    /// 授权变更后下一次读取立即看到新权限。成员进退用例先证明缓存确实命中（绕过服务直接改库仍返回旧值），
    /// 其余用例走同一条缓存路径，验证经服务或页面钩子的变更让缓存失效。
    /// </summary>
    public class CacheInvalidationTests : RbacTestBase
    {
        [Fact]
        public async Task MembershipJoinAndLeave_InvalidatesCachedPermissions()
        {
            var userId = await SeedUserAsync("cache_member");
            var roleId = await SeedRoleAsync("R_CACHE_MEMBER", ViewB);
            var groupId = await SeedGroupAsync("G_CACHE_MEMBER");
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            var session = SessionFor("cache_member");

            Assert.DoesNotContain(ViewB, await session.GetGrantedPermissionsAsync());
            await ProveCacheIsHitAsync(session, groupId, userId);

            await Groups.AddMembersAsync(groupId, new[] { userId });
            Assert.Contains(ViewB, await session.GetGrantedPermissionsAsync());

            await Groups.RemoveMembersAsync(groupId, new[] { userId });
            Assert.DoesNotContain(ViewB, await session.GetGrantedPermissionsAsync());
            Assert.False(await session.HasPermissionAsync(ViewB));
        }

        [Fact]
        public async Task GroupRoleAssignAndRemove_InvalidatesMembersCachedPermissions()
        {
            var first = await SeedUserAsync("cache_gr_1");
            var second = await SeedUserAsync("cache_gr_2");
            var roleId = await SeedRoleAsync("R_CACHE_GROUP", ViewB);
            var groupId = await SeedGroupAsync("G_CACHE_GROUP");
            await Groups.AddMembersAsync(groupId, new[] { first, second });
            var s1 = SessionFor("cache_gr_1");
            var s2 = SessionFor("cache_gr_2");
            Assert.Empty(await s1.GetGrantedPermissionsAsync());
            Assert.Empty(await s2.GetGrantedPermissionsAsync());

            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            Assert.Equal(new[] { ViewB }, await s1.GetGrantedPermissionsAsync());
            Assert.Equal(new[] { ViewB }, await s2.GetGrantedPermissionsAsync());

            await Groups.RemoveRolesAsync(groupId, new[] { roleId });
            Assert.Empty(await s1.GetGrantedPermissionsAsync());
            Assert.Empty(await s2.GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task RoleGrantChange_InvalidatesMembersWhoHoldTheRoleThroughAGroup()
        {
            var userId = await SeedUserAsync("cache_role_grant");
            var roleId = await SeedRoleAsync("R_CACHE_GRANT", ViewB);
            var groupId = await SeedGroupAsync("G_CACHE_GRANT");
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.AddMembersAsync(groupId, new[] { userId });
            var session = SessionFor("cache_role_grant");
            Assert.Equal(new[] { ViewB }, await session.GetGrantedPermissionsAsync());

            await RoleGrants.SaveRoleGrantsAsync(roleId, new[] { ViewB, ViewA });
            Assert.Equal(new[] { ViewA, ViewB }, (await session.GetGrantedPermissionsAsync()).OrderBy(c => c));

            await RoleGrants.SaveRoleGrantsAsync(roleId, Array.Empty<string>());
            Assert.Empty(await session.GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task GatewayMemberInsertAndDelete_InvalidateImmediately()
        {
            var userId = await SeedUserAsync("cache_gw_member");
            var roleId = await SeedRoleAsync("R_CACHE_GW", ViewB);
            var groupId = await SeedGroupAsync("G_CACHE_GW");
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            var session = SessionFor("cache_gw_member");
            Assert.Empty(await session.GetGrantedPermissionsAsync());
            using var host = CreateHostServices();
            var gateway = new DataOperations(host);

            await gateway.BatchSaveAsync(nameof(SysUserGroupMember), new BatchSaveDto<SysUserGroupMember>
            {
                Inserts = new List<SysUserGroupMember> { new() { GroupId = groupId, UserId = userId } }
            });
            Assert.Equal(new[] { ViewB }, await session.GetGrantedPermissionsAsync());

            var member = await Db.Queryable<SysUserGroupMember>().FirstAsync(m => m.GroupId == groupId);
            await gateway.BatchSaveAsync(nameof(SysUserGroupMember), new BatchSaveDto<SysUserGroupMember>
            {
                Deletes = new List<SysUserGroupMember> { new() { Id = member.Id } }
            });
            Assert.Empty(await session.GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task GatewayGroupRoleInsertAndDelete_InvalidateMembersImmediately()
        {
            var userId = await SeedUserAsync("cache_gw_role");
            var roleId = await SeedRoleAsync("R_CACHE_GW_ROLE", ViewB);
            var groupId = await SeedGroupAsync("G_CACHE_GW_ROLE");
            await Groups.AddMembersAsync(groupId, new[] { userId });
            var session = SessionFor("cache_gw_role");
            Assert.Empty(await session.GetGrantedPermissionsAsync());
            using var host = CreateHostServices();
            var gateway = new DataOperations(host);

            await gateway.BatchSaveAsync(nameof(SysUserGroupRole), new BatchSaveDto<SysUserGroupRole>
            {
                Inserts = new List<SysUserGroupRole> { new() { GroupId = groupId, RoleId = roleId } }
            });
            Assert.Equal(new[] { ViewB }, await session.GetGrantedPermissionsAsync());

            var link = await Db.Queryable<SysUserGroupRole>().FirstAsync(r => r.GroupId == groupId);
            await gateway.BatchSaveAsync(nameof(SysUserGroupRole), new BatchSaveDto<SysUserGroupRole>
            {
                Deletes = new List<SysUserGroupRole> { new() { Id = link.Id } }
            });
            Assert.Empty(await session.GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task DisablingGroupThroughGateway_InvalidatesMembersImmediately()
        {
            var userId = await SeedUserAsync("cache_disable_group");
            var roleId = await SeedRoleAsync("R_CACHE_DISABLE", ViewB);
            var groupId = await SeedGroupAsync("G_CACHE_DISABLE");
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.AddMembersAsync(groupId, new[] { userId });
            var session = SessionFor("cache_disable_group");
            Assert.Equal(new[] { ViewB }, await session.GetGrantedPermissionsAsync());
            using var host = CreateHostServices();

            await new DataOperations(host).BatchSaveAsync(nameof(SysUserGroup), new BatchSaveDto<SysUserGroup>
            {
                Updates = new List<SysUserGroup> { new() { Id = groupId, GroupCode = "G_CACHE_DISABLE", GroupName = "G_CACHE_DISABLE", OrgId = "TEST", IsEnabled = false } }
            });

            Assert.Empty(await session.GetGrantedPermissionsAsync());
        }

        /// <summary>绕过服务直接插入成员行：缓存未失效，仍返回旧结果。随后删掉该行恢复原状。</summary>
        private async Task ProveCacheIsHitAsync(ACLPlugins.Core.Rbac.Services.CurrentUserService session, long groupId, long userId)
        {
            var sneaky = new SysUserGroupMember { Id = 991001L, GroupId = groupId, UserId = userId };
            await Db.Insertable(sneaky).ExecuteCommandAsync();
            Assert.DoesNotContain(ViewB, await session.GetGrantedPermissionsAsync());
            await Db.Deleteable<SysUserGroupMember>().Where(m => m.Id == sneaky.Id).ExecuteCommandAsync();
        }
    }
}

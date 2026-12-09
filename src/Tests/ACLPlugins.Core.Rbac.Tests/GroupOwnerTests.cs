using ACLPlugins.Tests;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac.Tests
{
    /// <summary>管理员在用户组里设置、取消组长。普通成员不能改成员类型。</summary>
    public class GroupOwnerTests : RbacTestBase
    {
        public GroupOwnerTests()
        {
            SeededRoleOrg = "F01";
            Db.Insertable(new SysOrg { Id = 1, OrgCode = "F01", OrgName = "F01", OrgType = OrgType.Plant, IdPath = "/1/", IsEnabled = true, IsLoginOrg = true }).ExecuteCommand();
            Db.Insertable(new SysOrg { Id = 2, OrgCode = "F02", OrgName = "F02", OrgType = OrgType.Plant, IdPath = "/2/", IsEnabled = true, IsLoginOrg = true }).ExecuteCommand();
        }

        /// <summary>以某个登录用户的身份拿服务：守卫和当前用户都换成他自己。</summary>
        private UserGroupAppService GroupsAs(string userCode)
        {
            var session = SessionFor(userCode);
            return new UserGroupAppService(
                Db,
                Services.GetRequiredService<IRepository<SysUserGroupMember>>(),
                Services.GetRequiredService<IRepository<SysUserGroupRole>>(),
                Services.GetRequiredService<IRbacAuditWriter>(),
                Services.GetRequiredService<IPermissionCacheInvalidator>(),
                Services.GetRequiredService<IUnitOfWorkManager>(),
                new OrgMembershipGuard(Db, session),
                session);
        }

        private Task SeedMemberAsync(long groupId, long userId, UserGroupMemberType type)
            => Db.Insertable(new SysUserGroupMember { Id = NewId(), GroupId = groupId, UserId = userId, MemberType = type })
                .ExecuteCommandAsync();

        private Task<SysUserGroupMember> MemberRowAsync(long groupId, long userId)
            => Db.Queryable<SysUserGroupMember>().Where(m => m.GroupId == groupId && m.UserId == userId).FirstAsync();

        [Fact]
        public async Task NonOwner_CannotSetOwner()
        {
            var plain = await SeedUserAsync("plain_member", "F01");
            var target = await SeedUserAsync("set_target", "F01");
            var groupId = await SeedGroupAsync("G_NON_OWNER", "F01");
            await SeedMemberAsync(groupId, plain, UserGroupMemberType.Member);
            await SeedMemberAsync(groupId, target, UserGroupMemberType.Member);

            await BusinessThrowAssert.ThrowsAsync(
                () => GroupsAs("plain_member").SetMemberTypeAsync(groupId, target, UserGroupMemberType.Owner),
                "ForbiddenException", "FORBIDDEN");

            Assert.Equal(UserGroupMemberType.Member, (await MemberRowAsync(groupId, target)).MemberType);
        }

        [Fact]
        public async Task Admin_CannotDemoteLastOwner()
        {
            var owner = await SeedUserAsync("last_admin_owner", "F01");
            var groupId = await SeedGroupAsync("G_LAST_ADMIN_OWNER", "F01");
            await SeedMemberAsync(groupId, owner, UserGroupMemberType.Owner);

            var ex = await BusinessThrowAssert.ThrowsAsync(
                () => Groups.SetMemberTypeAsync(groupId, owner, UserGroupMemberType.Member), "InvalidRequestException", "INVALID_REQUEST");

            Assert.Contains("至少要保留一名组长", ex.Message);
            Assert.Equal(UserGroupMemberType.Owner, (await MemberRowAsync(groupId, owner)).MemberType);
        }

        [Fact]
        public async Task Admin_SetsOwnerFromMemberTab_AndAudits()
        {
            var member = await SeedUserAsync("admin_set_target", "F01");
            var groupId = await SeedGroupAsync("G_ADMIN_SET", "F01");
            await SeedMemberAsync(groupId, member, UserGroupMemberType.Member);

            // 基类的 Groups 是平台管理员会话，走管理员路径。
            await Groups.SetMemberTypeAsync(groupId, member, UserGroupMemberType.Owner);

            Assert.Equal(UserGroupMemberType.Owner, (await MemberRowAsync(groupId, member)).MemberType);
            Assert.Single(
                await AuditRowsAsync(RbacAuditChangeType.GroupOwner),
                r => r.Operation == RbacAuditOperation.Added && r.SubjectId == member);
        }

        [Fact]
        public async Task Admin_SetOwner_Twice_DoesNotInsertSecondRow()
        {
            var member = await SeedUserAsync("admin_set_once", "F01");
            var groupId = await SeedGroupAsync("G_ADMIN_ONCE", "F01");
            await SeedMemberAsync(groupId, member, UserGroupMemberType.Member);

            await Groups.SetMemberTypeAsync(groupId, member, UserGroupMemberType.Owner);
            await Groups.SetMemberTypeAsync(groupId, member, UserGroupMemberType.Owner);

            Assert.Equal(1, await Db.Queryable<SysUserGroupMember>().CountAsync(m => m.GroupId == groupId && m.UserId == member));
            Assert.Equal(UserGroupMemberType.Owner, (await MemberRowAsync(groupId, member)).MemberType);
        }

        [Fact]
        public async Task Admin_SetOwner_OnNonMember_InsertsAsOwner()
        {
            var stranger = await SeedUserAsync("not_in_group", "F01");
            var groupId = await SeedGroupAsync("G_NO_SUCH_MEMBER", orgId: "F01");

            await Groups.SetMemberTypeAsync(groupId, stranger, UserGroupMemberType.Owner);

            Assert.Equal(UserGroupMemberType.Owner, (await MemberRowAsync(groupId, stranger)).MemberType);
            Assert.Single(await AuditRowsAsync(RbacAuditChangeType.GroupMember), r => r.SubjectId == stranger);
            Assert.Single(await AuditRowsAsync(RbacAuditChangeType.GroupOwner), r => r.SubjectId == stranger);
        }

        [Fact]
        public async Task UnsetOwner_OnNonMember_IsRejected()
        {
            var stranger = await SeedUserAsync("unset_stranger", "F01");
            var groupId = await SeedGroupAsync("G_UNSET_STRANGER");

            var ex = await BusinessThrowAssert.ThrowsAsync(
                () => Groups.SetMemberTypeAsync(groupId, stranger, UserGroupMemberType.Member), "InvalidRequestException", "INVALID_REQUEST");
            Assert.Contains("不在该用户组里", ex.Message);
        }
    }
}

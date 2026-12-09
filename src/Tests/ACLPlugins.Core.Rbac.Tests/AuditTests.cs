using ACLPlugins.Tests;
using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac.Tests
{
    /// <summary>三类授权变更（角色权限码、组角色、组成员）都写审计，审计行只追加。</summary>
    public class AuditTests : RbacTestBase
    {
        [Fact]
        public async Task RoleGrantChange_IsAudited_AndNoOpSavesAreNot()
        {
            var roleId = await SeedRoleAsync("R_AUDIT_GRANTS");

            var lowerView = ViewA.ToLowerInvariant();
            await RoleGrants.SaveRoleGrantsAsync(roleId, new[] { ViewA, AddA });
            await RoleGrants.SaveRoleGrantsAsync(roleId, new[] { ViewA, AddA });
            await RoleGrants.SaveRoleGrantsAsync(roleId, new[] { ViewA });
            await RoleGrants.SaveRoleGrantsAsync(roleId, new[] { lowerView });

            var rows = await AuditRowsAsync(RbacAuditChangeType.RolePermission);
            Assert.Equal(5, rows.Count);
            Assert.Equal(
                new[] { AddA, ViewA, lowerView },
                rows.Where(r => r.Operation == RbacAuditOperation.Added).Select(r => r.SubjectCode).OrderBy(c => c, StringComparer.Ordinal));
            Assert.Equal(
                new[] { AddA, ViewA },
                rows.Where(r => r.Operation == RbacAuditOperation.Removed).Select(r => r.SubjectCode).OrderBy(c => c, StringComparer.Ordinal));
            Assert.All(rows, r =>
            {
                Assert.Equal(roleId, r.TargetId);
                Assert.Equal("R_AUDIT_GRANTS", r.TargetCode);
                Assert.Null(r.SubjectId);
                Assert.Equal(Operator, r.OperatorId);
                Assert.True(r.OccurredAt > DateTime.UtcNow.AddMinutes(-5));
            });
            Assert.Equal(3, rows.Select(r => r.BatchId).Distinct().Count());
        }

        [Fact]
        public async Task RoleGrantEditedThroughGrantChildGrid_IsAudited()
        {
            var roleId = await SeedRoleAsync("R_AUDIT_GRID");
            using var host = CreateHostServices();
            var gateway = new DataOperations(host);

            await gateway.BatchSaveAsync(nameof(SysPermGrant), new BatchSaveDto<SysPermGrant>
            {
                Inserts = new List<SysPermGrant> { new() { RoleId = roleId, PermissionCode = ViewB } }
            });
            var grant = await Db.Queryable<SysPermGrant>().FirstAsync(g => g.RoleId == roleId);
            await gateway.BatchSaveAsync(nameof(SysPermGrant), new BatchSaveDto<SysPermGrant>
            {
                Deletes = new List<SysPermGrant> { new() { Id = grant.Id } }
            });

            var rows = await AuditRowsAsync(RbacAuditChangeType.RolePermission);
            Assert.Equal(new[] { RbacAuditOperation.Added, RbacAuditOperation.Removed }, rows.Select(r => r.Operation));
            Assert.All(rows, r =>
            {
                Assert.Equal(ViewB, r.SubjectCode);
                Assert.Equal("R_AUDIT_GRID", r.TargetCode);
                Assert.Equal(Operator, r.OperatorId);
            });
        }

        [Fact]
        public async Task GroupRoleAssignAndRemove_IsAudited()
        {
            var roleId = await SeedRoleAsync("R_AUDIT_GROUP_ROLE", ViewA);
            var groupId = await SeedGroupAsync("G_AUDIT_ROLE");

            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.RemoveRolesAsync(groupId, new[] { roleId });

            var rows = await AuditRowsAsync(RbacAuditChangeType.GroupRole);
            Assert.Equal(new[] { RbacAuditOperation.Added, RbacAuditOperation.Removed }, rows.Select(r => r.Operation));
            Assert.All(rows, r =>
            {
                Assert.Equal(groupId, r.TargetId);
                Assert.Equal("G_AUDIT_ROLE", r.TargetCode);
                Assert.Equal(roleId, r.SubjectId);
                Assert.Equal("R_AUDIT_GROUP_ROLE", r.SubjectCode);
                Assert.Equal(Operator, r.OperatorId);
            });
        }

        [Fact]
        public async Task MembershipJoinAndLeave_IsAudited()
        {
            var userId = await SeedUserAsync("audit_member");
            var groupId = await SeedGroupAsync("G_AUDIT_MEMBER");

            await Groups.AddMembersAsync(groupId, new[] { userId });
            await Groups.AddMembersAsync(groupId, new[] { userId });
            await Groups.RemoveMembersAsync(groupId, new[] { userId });

            var rows = await AuditRowsAsync(RbacAuditChangeType.GroupMember);
            Assert.Equal(new[] { RbacAuditOperation.Added, RbacAuditOperation.Removed }, rows.Select(r => r.Operation));
            Assert.All(rows, r =>
            {
                Assert.Equal(groupId, r.TargetId);
                Assert.Equal("G_AUDIT_MEMBER", r.TargetCode);
                Assert.Equal(userId, r.SubjectId);
                Assert.Equal("audit_member", r.SubjectCode);
                Assert.Equal(Operator, r.OperatorId);
            });
        }

        [Fact]
        public async Task GroupCreatedWithMembersAndRoles_ThroughGateway_IsAudited()
        {
            var userId = await SeedUserAsync("gw_member");
            var roleId = await SeedRoleAsync("R_GW", ViewB);
            var payload = JsonSerializer.SerializeToElement(new
            {
                Id = 0,
                OrgId = "TEST", GroupCode = "G_GW",
                GroupName = "网关组",
                IsEnabled = true,
                __editedChildren = new[] { "Members", "Roles" },
                Members = new[] { new { UserId = userId } },
                Roles = new[] { new { RoleId = roleId } }
            });

            await new DataOperations(Services).SaveAsync(nameof(SysUserGroup), payload);

            Assert.Single(await AuditRowsAsync(RbacAuditChangeType.GroupMember), r => r.Operation == RbacAuditOperation.Added && r.SubjectId == userId);
            Assert.Single(await AuditRowsAsync(RbacAuditChangeType.GroupRole), r => r.Operation == RbacAuditOperation.Added && r.SubjectId == roleId);
            Assert.Equal(new[] { ViewB }, await SessionFor("gw_member").GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task DeletingGroup_RemovesAndAuditsItsMembersAndRoles()
        {
            var userId = await SeedUserAsync("deleted_group_member");
            var roleId = await SeedRoleAsync("R_DELETED_GROUP", ViewB);
            var groupId = await SeedGroupAsync("G_TO_DELETE");
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.AddMembersAsync(groupId, new[] { userId });
            var session = SessionFor("deleted_group_member");
            Assert.Equal(new[] { ViewB }, await session.GetGrantedPermissionsAsync());
            using var host = CreateHostServices();

            await new DataOperations(host).BatchSaveAsync(nameof(SysUserGroup), new BatchSaveDto<SysUserGroup>
            {
                Deletes = new List<SysUserGroup> { new() { Id = groupId } }
            });

            Assert.Empty(await MemberIdsAsync(groupId));
            Assert.Empty(await Db.Queryable<SysUserGroupRole>().Where(r => r.GroupId == groupId).ToListAsync());
            Assert.Single(await AuditRowsAsync(RbacAuditChangeType.GroupMember), r => r.Operation == RbacAuditOperation.Removed && r.SubjectId == userId);
            Assert.Single(await AuditRowsAsync(RbacAuditChangeType.GroupRole), r => r.Operation == RbacAuditOperation.Removed && r.SubjectId == roleId);
            Assert.Empty(await session.GetGrantedPermissionsAsync());
        }

        [Fact]
        public async Task RejectedMembership_LeavesNoAuditRow()
        {
            var outsider = await SeedUserAsync("audit_outsider", "ORG-B");
            var groupId = await SeedGroupAsync("G_AUDIT_ORG", orgId: "ORG-A");

            await BusinessThrowAssert.ThrowsAsync(() => Groups.AddMembersAsync(groupId, new[] { outsider }), "ForbiddenException", "FORBIDDEN");

            Assert.Empty(await AuditRowsAsync(RbacAuditChangeType.GroupMember));
        }

        [Fact]
        public async Task AuditRowsOfAllThreeTypes_AreAppendOnly()
        {
            var userId = await SeedUserAsync("append_only_member");
            var roleId = await SeedRoleAsync("R_APPEND_ONLY");
            var groupId = await SeedGroupAsync("G_APPEND_ONLY");
            await RoleGrants.SaveRoleGrantsAsync(roleId, new[] { ViewA });
            await Groups.AssignRolesAsync(groupId, new[] { roleId });
            await Groups.AddMembersAsync(groupId, new[] { userId });

            var rows = await Db.Queryable<SysRbacAuditLog>().ToListAsync();
            Assert.Equal(
                new[] { RbacAuditChangeType.RolePermission, RbacAuditChangeType.GroupRole, RbacAuditChangeType.GroupMember }.OrderBy(t => t),
                rows.Select(r => r.ChangeType).OrderBy(t => t));

            using var scope = Services.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IRepository<SysRbacAuditLog>>();
            Assert.IsType<AppendOnlyRepository<SysRbacAuditLog>>(repo);
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.HardDeleteAsync(_ => true));
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.DeleteAsync(_ => true));
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.UpdateManyAsync(rows));

            using var host = CreateHostServices();
            foreach (var row in rows)
            {
                row.SubjectCode = "CMD.Tampered.X.View";
                await Assert.ThrowsAsync<InvalidOperationException>(() => repo.UpdateAsync(row));
                await Assert.ThrowsAsync<InvalidOperationException>(() => repo.DeleteAsync(row));
                await Assert.ThrowsAsync<InvalidOperationException>(() => repo.HardDeleteAsync(row));

                // Shell 与 Host 两个网关都拒绝：Host 容器里是普通仓储，靠审计页钩子拦住
                foreach (var gateway in new[] { new DataOperations(Services), new DataOperations(host) })
                {
                    await Assert.ThrowsAnyAsync<Exception>(() => gateway.BatchSaveAsync(nameof(SysRbacAuditLog), new BatchSaveDto<SysRbacAuditLog>
                    {
                        Updates = new List<SysRbacAuditLog> { new() { Id = row.Id, ChangeType = row.ChangeType, Operation = row.Operation, SubjectCode = "CMD.Tampered.X.View" } }
                    }));
                    await Assert.ThrowsAnyAsync<Exception>(() => gateway.BatchSaveAsync(nameof(SysRbacAuditLog), new BatchSaveDto<SysRbacAuditLog>
                    {
                        Deletes = new List<SysRbacAuditLog> { new() { Id = row.Id } }
                    }));
                    await Assert.ThrowsAnyAsync<Exception>(() => gateway.BatchSaveAsync(nameof(SysRbacAuditLog), new BatchSaveDto<SysRbacAuditLog>
                    {
                        Inserts = new List<SysRbacAuditLog> { new() { ChangeType = row.ChangeType, Operation = RbacAuditOperation.Added, SubjectCode = "CMD.Forged.X.View" } }
                    }));
                }
            }

            var after = await Db.Queryable<SysRbacAuditLog>().ToListAsync();
            Assert.Equal(rows.Count, after.Count);
            Assert.DoesNotContain(after, r => r.SubjectCode.StartsWith("CMD.Tampered") || r.SubjectCode.StartsWith("CMD.Forged"));
            Assert.All(after, r => Assert.False(r.IsDeleted));
        }

        [Fact]
        public async Task RolePermissionAudit_Uses_Catalog_Name()
        {
            Db.CodeFirst.InitTables(typeof(SysPageView), typeof(SysViewCommand), typeof(SysModuleApi));
            await Db.Insertable(new SysModule { Id = 880100, ModuleCode = "Product", DisplayName = "产品管理模块", IsEnabled = true }).ExecuteCommandAsync();
            await Db.Insertable(new SysPageView { Id = 880101, ModuleId = 880100, ViewCode = "Product", DisplayName = "产品管理" }).ExecuteCommandAsync();
            await Db.Insertable(new SysViewCommand { Id = 880102, PageViewId = 880101, ButtonCode = "CMD.Product.Product.View", DisplayName = "进入页面" }).ExecuteCommandAsync();
            await Db.Insertable(new SysModuleApi
            {
                Id = 880103, ModuleId = 880100, ServiceName = "Chat", MethodName = "List", HttpMethod = "GET",
                FullPath = "/api/ai/conversations", Description = "当前用户的会话列表", PermissionCode = "API.AiAssistant.Chat.View"
            }).ExecuteCommandAsync();

            var roleId = await SeedRoleAsync("R_AUDIT_NAME");
            await RoleGrants.SaveRoleGrantsAsync(roleId, new[] { "CMD.Product.Product.View" });

            var written = Assert.Single(await AuditRowsAsync(RbacAuditChangeType.RolePermission));
            Assert.Equal("CMD.Product.Product.View", written.SubjectCode);
            Assert.Equal("产品管理模块 / 产品管理 / 进入页面", written.SubjectName);

            var legacy = new SysRbacAuditLog
            {
                ChangeType = RbacAuditChangeType.RolePermission,
                Operation = RbacAuditOperation.Added,
                TargetId = roleId,
                TargetName = "质量工程师",
                SubjectCode = "API.AiAssistant.Chat.View",
                SubjectName = "API.AiAssistant.Chat.View",
                OperatorId = Operator
            };
            await RbacNameLookup.FillMissingAuditNamesAsync(Db, new[] { legacy });
            Assert.Equal("产品管理模块 / 当前用户的会话列表", legacy.SubjectName);
        }
    }
}

using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using Xunit;
using Xunit.Abstractions;

namespace ACLPlugins.Core.Rbac.Tests;

public class RoleSavePerformanceAndIntegrityTests : RbacTestBase
{
    private readonly ITestOutputHelper _output;

    public RoleSavePerformanceAndIntegrityTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task BatchSave_InsertSysRoleWithOrganization_ExecutesMinimalSqlQueries()
    {
        await Db.Insertable(new SysOrg
        {
            Id = NewId(),
            OrgCode = "DEFAULT",
            OrgName = "默认组织",
            IsLoginOrg = true,
            IsEnabled = true
        }).ExecuteCommandAsync();

        var sqlLog = new List<string>();
        Db.Aop.OnLogExecuting = (sql, _) => sqlLog.Add(sql.Trim().Replace("\r\n", " ").Replace("\n", " "));

        const string payloadJson = """
        {
          "entity": "SysRole",
          "viewCode": "SysRole",
          "inserts": [
            {
              "IsEnabled": true,
              "RoleCode": "Role3",
              "RoleName": "Role3",
              "Organizations": [
                { "orgId": "DEFAULT", "__editedChildren": [] }
              ],
              "__editedChildren": ["organizations"]
            }
          ],
          "updates": [],
          "deletes": []
        }
        """;

        using var doc = JsonDocument.Parse(payloadJson);
        bool saved;
        try
        {
            saved = await new DataOperations(Services).BatchSavePayloadAsync("SysRole", doc.RootElement, "SysRole");
        }
        finally
        {
            Db.Aop.OnLogExecuting = null;
        }

        Assert.True(saved);

        for (var i = 0; i < sqlLog.Count; i++)
            _output.WriteLine($"[{i + 1:D2}] {sqlLog[i]}");

        var role = await Db.Queryable<SysRole>().Where(r => r.RoleCode == "Role3").FirstAsync();
        Assert.NotNull(role);
        var orgLinks = await Db.Queryable<SysRoleOrg>().Where(o => o.RoleId == role.Id).ToListAsync();
        Assert.Single(orgLinks);
        Assert.Equal("DEFAULT", orgLinks[0].OrgId);

        // 预算：1 次查 SysOrg（或缓存 0 次）+ 1 次查重 SysRole + 1 次 INSERT SysRole + 1 次 INSERT SysRoleOrg <= 6 条 SQL
        Assert.True(
            sqlLog.Count <= 6,
            $"新增单条 SysRole + 1 条 SysRoleOrg 执行了 {sqlLog.Count} 条 SQL（超过预算 6 条）：\n" +
            string.Join("\n", sqlLog.Select((s, idx) => $"  [{idx + 1:D2}] {s}")));
    }

    [Fact]
    public async Task BatchSave_ParentAndChildrenInsertAndUpdate_StillEnforcesAllInvariants()
    {
        await Db.Insertable(new[]
        {
            new SysOrg { Id = NewId(), OrgCode = "ORG_A", OrgName = "组织A", IsLoginOrg = true, IsEnabled = true },
            new SysOrg { Id = NewId(), OrgCode = "ORG_B", OrgName = "组织B", IsLoginOrg = true, IsEnabled = true },
            new SysOrg { Id = NewId(), OrgCode = "ORG_DISABLED", OrgName = "停用组织", IsLoginOrg = true, IsEnabled = false }
        }).ExecuteCommandAsync();

        var ops = new DataOperations(Services);

        // 1. 父子一起新增（多组织）
        using (var doc = JsonDocument.Parse("""
        {
          "inserts": [
            {
              "RoleCode": "R_MULTI",
              "RoleName": "多组织角色",
              "IsEnabled": true,
              "Organizations": [
                { "orgId": "ORG_A", "__editedChildren": [] },
                { "orgId": "ORG_B", "__editedChildren": [] }
              ],
              "__editedChildren": ["organizations"]
            }
          ],
          "updates": [],
          "deletes": []
        }
        """))
        {
            Assert.True(await ops.BatchSavePayloadAsync("SysRole", doc.RootElement, "SysRole"));
        }

        var role = await Db.Queryable<SysRole>().Where(r => r.RoleCode == "R_MULTI").SingleAsync();
        var links = await Db.Queryable<SysRoleOrg>().Where(o => o.RoleId == role.Id).OrderBy(o => o.OrgId).ToListAsync();
        Assert.Equal(new[] { "ORG_A", "ORG_B" }, links.Select(x => x.OrgId).ToArray());

        // 2. 父子一起修改（替换所属组织为仅 ORG_B）
        using (var doc = JsonDocument.Parse($$"""
        {
          "inserts": [],
          "updates": [
            {
              "id": "{{role.Id}}",
              "RoleCode": "R_MULTI",
              "RoleName": "已改名角色",
              "IsEnabled": true,
              "Organizations": [
                { "id": "{{links[1].Id}}", "roleId": "{{role.Id}}", "orgId": "ORG_B", "__editedChildren": [] }
              ],
              "__editedChildren": ["organizations"]
            }
          ],
          "deletes": []
        }
        """))
        {
            Assert.True(await ops.BatchSavePayloadAsync("SysRole", doc.RootElement, "SysRole"));
        }

        var updatedLinks = await Db.Queryable<SysRoleOrg>().Where(o => o.RoleId == role.Id).ToListAsync();
        Assert.Single(updatedLinks);
        Assert.Equal("ORG_B", updatedLinks[0].OrgId);

        // 3. 非法：空组织被拒且回滚
        using (var doc = JsonDocument.Parse("""
        {
          "inserts": [
            { "RoleCode": "R_NO_ORG", "RoleName": "无组织", "IsEnabled": true, "Organizations": [], "__editedChildren": ["organizations"] }
          ]
        }
        """))
        {
            await Assert.ThrowsAsync<InvalidRequestException>(() => ops.BatchSavePayloadAsync("SysRole", doc.RootElement, "SysRole"));
            Assert.False(await Db.Queryable<SysRole>().AnyAsync(r => r.RoleCode == "R_NO_ORG"));
        }

        // 4. 非法：* 与具体组织混选被拒
        using (var doc = JsonDocument.Parse("""
        {
          "inserts": [
            {
              "RoleCode": "R_MIX",
              "RoleName": "混选",
              "IsEnabled": true,
              "Organizations": [
                { "orgId": "*", "__editedChildren": [] },
                { "orgId": "ORG_A", "__editedChildren": [] }
              ],
              "__editedChildren": ["organizations"]
            }
          ]
        }
        """))
        {
            await Assert.ThrowsAsync<InvalidRequestException>(() => ops.BatchSavePayloadAsync("SysRole", doc.RootElement, "SysRole"));
            Assert.False(await Db.Queryable<SysRole>().AnyAsync(r => r.RoleCode == "R_MIX"));
        }

        // 5. 非法：同组织下 RoleCode 冲突被拒
        using (var doc = JsonDocument.Parse("""
        {
          "inserts": [
            {
              "RoleCode": "R_MULTI",
              "RoleName": "重复编码",
              "IsEnabled": true,
              "Organizations": [
                { "orgId": "ORG_B", "__editedChildren": [] }
              ],
              "__editedChildren": ["organizations"]
            }
          ]
        }
        """))
        {
            await Assert.ThrowsAsync<ConflictException>(() => ops.BatchSavePayloadAsync("SysRole", doc.RootElement, "SysRole"));
        }

        // 6. 非法：停用组织被拒
        using (var doc = JsonDocument.Parse("""
        {
          "inserts": [
            {
              "RoleCode": "R_DISABLED_ORG",
              "RoleName": "停用组织角色",
              "IsEnabled": true,
              "Organizations": [
                { "orgId": "ORG_DISABLED", "__editedChildren": [] }
              ],
              "__editedChildren": ["organizations"]
            }
          ]
        }
        """))
        {
            await Assert.ThrowsAsync<InvalidRequestException>(() => ops.BatchSavePayloadAsync("SysRole", doc.RootElement, "SysRole"));
            Assert.False(await Db.Queryable<SysRole>().AnyAsync(r => r.RoleCode == "R_DISABLED_ORG"));
        }
    }
}

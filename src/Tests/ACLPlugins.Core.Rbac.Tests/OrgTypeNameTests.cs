using ACL.SharedEntities;

namespace ACLPlugins.Core.Rbac.Tests;

public class OrgTypeNameTests : RbacTestBase
{
    [Fact]
    public async Task Names_ResolveIdsAndCodes_OnlyWithinOrgHierarchy()
    {
        Db.CodeFirst.InitTables<Taxonomy, TaxonomyTerm>();
        await Db.Insertable(new[] {
            new Taxonomy { Id = 101, Code = "OrgHierarchy", Name = "组织层级" },
            new Taxonomy { Id = 102, Code = "Other", Name = "其他" }
        }).ExecuteCommandAsync();
        await Db.Insertable(new[] {
            new TaxonomyTerm { Id = 900622098773311488, TaxonomyId = 101, Code = "Dept", Name = "部门", IsEnabled = false },
            new TaxonomyTerm { Id = 202, TaxonomyId = 102, Code = "Dept", Name = "其他分类" },
            new TaxonomyTerm { Id = 203, TaxonomyId = 101, Code = "Deleted", Name = "已删除", IsDeleted = true }
        }).ExecuteCommandAsync();
        var rows = new[] {
            new SysOrg { OrgType = "900622098773311488" },
            new SysOrg { OrgType = "Dept" },
            new SysOrg { OrgType = "203" },
            new SysOrg { OrgType = "" }
        };
        await new Probe().Load(rows, Services);
        Assert.Equal(new[] { "部门", "部门", "203", "" }, rows.Select(x => x.OrgTypeName));
        Assert.Equal("900622098773311488", rows[0].OrgType);
        rows[0].OrgType = "Changed";
        Assert.Equal("Changed", rows[0].OrgTypeName);
        Assert.DoesNotContain(Db.DbMaintenance.GetColumnInfosByTableName("SYS_ORG", false),
            column => column.DbColumnName == nameof(SysOrg.OrgTypeName));
    }

    private sealed class Probe : SysOrgPageView
    {
        public Task Load(IReadOnlyList<SysOrg> rows, IServiceProvider sp) => OnFetchedAsync(rows, sp);
    }
}

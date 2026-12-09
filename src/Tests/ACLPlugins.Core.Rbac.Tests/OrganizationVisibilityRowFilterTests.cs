using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
namespace ACLPlugins.Core.Rbac.Tests;
public class OrganizationVisibilityRowFilterTests : RbacTestBase
{
    [Fact]
    public async Task RowFilter_RestrictsOrganizationRows_AndRefreshesOnSessionChange()
    {
        var user = await SeedUserAsync("orgadmin", "A", "B");
        await Db.Updateable<SysUserOrg>().SetColumns(x => x.IsOrgAdmin == true)
            .Where(x => x.UserId == user && x.OrgId == "A").ExecuteCommandAsync();
        var current = SessionFor("orgadmin", "A");
        using var sp = new ServiceCollection().AddSingleton<ISqlSugarClient>(Db)
            .AddSingleton<ICurrentUserService>(current)
            .AddSingleton<IOrgMembershipGuard>(new OrgMembershipGuard(Db, current)).BuildServiceProvider();
        var filter = new OrganizationRowFilter();
        var expression = await filter.GetAsync(typeof(SysOrg), sp);
        var predicate = (Func<SysOrg, bool>)expression!.Compile();
        Assert.True(predicate(new SysOrg { OrgCode = "A" }));
        Assert.False(predicate(new SysOrg { OrgCode = "B" }));
        current.OrgId = "B";
        predicate = (Func<SysOrg, bool>)(await filter.GetAsync(typeof(SysOrg), sp))!.Compile();
        Assert.False(predicate(new SysOrg { OrgCode = "A" }));
        Assert.False(predicate(new SysOrg { OrgCode = "B" }));
    }
}

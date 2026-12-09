using ACLPlugins.Content.Tests.Functional;
using ACLPlugins.Core.Content;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Content.Tests.Isolation;

public abstract class SystemQueryEnterpriseRequiredCases : ContentFunctionalTestsBase
{
    protected SystemQueryEnterpriseRequiredCases(DbType kind) : base(kind) { }

    private async Task<IContentManager> SeedAsync()
    {
        var content = await ContentAsync();
        ContentItem e1, e2;
        using (DataAuthContext.LoadAll("准备数据：系统会话写两行，再落到 E1/E2 的全局"))
        {
            e1 = await SaveAsync(content, "E1GLOBAL", f: "same");
            e2 = await SaveAsync(content, "E2GLOBAL", f: "same");
        }
        SetScope(e1.Id, "*", "E1");
        SetScope(e2.Id, "*", "E2");
        return content;
    }

    [SkippableFact]
    public async Task System_List_With_Org_But_No_Enterprise_Is_Rejected_And_Never_Returns_E2_Global()
    {
        var content = await SeedAsync();
        IReadOnlyList<ContentItem>? rows = null;
        Exception? ex;
        using (DataAuthContext.LoadAll("被测：系统调用只给组织不给企业"))
            ex = await Record.ExceptionAsync(async () => rows = await content.ListAsync(Type, orgId: "ORG1"));

        Assert.False(rows?.Any(r => r.Code == "E2GLOBAL") ?? false, "系统调用只给组织时读出了 E2 的全局行");
        Assert.True(ex?.GetType().Name == "InvalidRequestException", $"期望 InvalidRequestException（INVALID_REQUEST），实际：{ex?.GetType().FullName}");
        Assert.Equal("INVALID_REQUEST", ex!.GetType().GetProperty("Code")?.GetValue(ex) as string);
    }

    [SkippableFact]
    public async Task System_Get_With_Org_But_No_Enterprise_Is_Rejected_And_Never_Returns_E2_Global()
    {
        var content = await SeedAsync();
        ContentItem? row = null;
        Exception? ex;
        using (DataAuthContext.LoadAll("被测：系统调用只给组织不给企业"))
            ex = await Record.ExceptionAsync(async () => row = await content.GetAsync(Type, "E2GLOBAL", orgId: "ORG1"));

        Assert.Null(row);
        Assert.True(ex?.GetType().Name == "InvalidRequestException", $"期望 InvalidRequestException（INVALID_REQUEST），实际：{ex?.GetType().FullName}");
        Assert.Equal("INVALID_REQUEST", ex!.GetType().GetProperty("Code")?.GetValue(ex) as string);
    }
}

public class SystemQueryEnterpriseRequiredTests_Sqlite() : SystemQueryEnterpriseRequiredCases(DbType.Sqlite);

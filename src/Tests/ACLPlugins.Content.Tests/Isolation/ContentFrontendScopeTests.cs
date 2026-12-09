using System.Text.RegularExpressions;
using Xunit;

namespace ACLPlugins.Content.Tests.Isolation;

/// <summary>组织/企业只来自会话：前端不发 orgId/enterpriseId，服务端增删改查都拒绝它们。</summary>
public class ContentFrontendScopeTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ACLPlugins.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("找不到仓库根");
    }

    private static string Foundation(params string[] parts)
        => File.ReadAllText(Path.Combine(new[] { Root(), "Modules", "Core", "ACLPlugins.Core.Foundation" }.Concat(parts).ToArray()));

    [Theory]
    [InlineData("ContentItemEditor.vue")]
    [InlineData("ContentItems.vue")]
    public void Frontend_Never_Sends_Org_Or_Enterprise(string file)
    {
        var text = Foundation("wwwroot", "content", file);
        Assert.DoesNotMatch(new Regex(@"[?&](orgId|enterpriseId)=", RegexOptions.IgnoreCase), text);
        Assert.DoesNotMatch(new Regex(@"^\s*(orgId|enterpriseId)\s*:\s*this\.", RegexOptions.IgnoreCase | RegexOptions.Multiline), text);
        Assert.DoesNotMatch(new Regex(@"@input=""e => (orgId|enterpriseId)\s*="), text);
    }

    [Theory]
    [InlineData("List")]
    [InlineData("Get")]
    [InlineData("Create")]
    [InlineData("Update")]
    [InlineData("Delete")]
    public void Controller_Rejects_Client_Scope_On_Every_Route(string action)
    {
        var text = Foundation("Content", "Controllers", "ContentController.cs");
        var m = Regex.Match(text, @"public async Task<[^\r\n(]*>\s+" + action + @"\s*\(.*?(?=\[ApiFunction|private )", RegexOptions.Singleline);
        Assert.True(m.Success, $"找不到 {action}");
        Assert.Contains("RejectClientScope(", m.Value);
    }

    [Fact]
    public void Update_Route_Requires_The_Clients_ETag()
    {
        var text = Foundation("Content", "Controllers", "ContentController.cs");
        var m = Regex.Match(text, @"public async Task<ApiResponse<JsonObject>>\s+Update\s*\(.*?(?=\[ApiFunction)", RegexOptions.Singleline);
        Assert.True(m.Success);
        Assert.Contains("body[\"etag\"]", m.Value);
        Assert.Matches(new Regex(@"IsNullOrWhiteSpace\(etag\)\)\s*return Fail"), m.Value);
        Assert.Contains("item.ETag = etag", m.Value);
        // 编辑器提交带 etag
        Assert.Contains("etag: this.etag", Foundation("wwwroot", "content", "ContentItemEditor.vue"));
    }
}

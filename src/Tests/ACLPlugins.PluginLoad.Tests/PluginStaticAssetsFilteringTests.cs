using System.Net;
using ACLPlugins.Runtime.Extensions;
using ACLPlugins.Runtime.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.PluginLoad.Tests;

public class PluginStaticAssetsFilteringTests
{
    [Fact]
    public async Task UsePluginStaticAssets_ServesActivePlugins_AndSkipsDisabledAndInternalDirectories()
    {
        var pluginsDir = Path.Combine(Path.GetTempPath(), $"acl_static_filter_{Guid.NewGuid():N}");
        try
        {
            await SeedPluginStaticAssetAsync(pluginsDir, "ActivePlugin", "ACLPlugins.ActivePlugin.dll", "active.js", "active");
            await SeedPluginStaticAssetAsync(pluginsDir, "DisabledPlugin", "ACLPlugins.DisabledPlugin.dll", "disabled.js", "disabled");
            await SeedPluginStaticAssetAsync(pluginsDir, ".temp_stage", "ACLPlugins.TempStage.dll", "temp.js", "temp");
            await SeedPluginStaticAssetAsync(pluginsDir, ".trash", "ACLPlugins.Trashed.dll", "trashed.js", "trashed");

            PluginStateFile.SetDisabled(pluginsDir, "DisabledPlugin", disabled: true);

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            await using var app = builder.Build();
            app.UsePluginStaticAssets(pluginsDir);

            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient { BaseAddress = new Uri(address) };

            var activeResp = await client.GetAsync("/_content/ACLPlugins.ActivePlugin/active.js");
            var disabledResp = await client.GetAsync("/_content/ACLPlugins.DisabledPlugin/disabled.js");
            var tempResp = await client.GetAsync("/_content/ACLPlugins.TempStage/temp.js");
            var trashResp = await client.GetAsync("/_content/ACLPlugins.Trashed/trashed.js");

            Assert.Equal(HttpStatusCode.OK, activeResp.StatusCode);
            Assert.Equal("active", await activeResp.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.NotFound, disabledResp.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, tempResp.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, trashResp.StatusCode);

            // 运行期热启用 DisabledPlugin、热停用 ActivePlugin、并新增 NewHotPlugin 目录，无需重启宿主即刻生效
            PluginStateFile.SetDisabled(pluginsDir, "DisabledPlugin", disabled: false);
            PluginStateFile.SetDisabled(pluginsDir, "ActivePlugin", disabled: true);
            await SeedPluginStaticAssetAsync(pluginsDir, "NewHotPlugin", "ACLPlugins.NewHotPlugin.dll", "hot.js", "hot-new");

            var enabledNowResp = await client.GetAsync("/_content/ACLPlugins.DisabledPlugin/disabled.js");
            var disabledNowResp = await client.GetAsync("/_content/ACLPlugins.ActivePlugin/active.js");
            var newHotResp = await client.GetAsync("/_content/ACLPlugins.NewHotPlugin/hot.js");
            var traversalResp = await client.GetAsync("/_content/ACLPlugins.DisabledPlugin/..%2FACLPlugins.DisabledPlugin.dll");

            Assert.Equal(HttpStatusCode.OK, enabledNowResp.StatusCode);
            Assert.Equal("disabled", await enabledNowResp.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.NotFound, disabledNowResp.StatusCode);
            Assert.Equal(HttpStatusCode.OK, newHotResp.StatusCode);
            Assert.Equal("hot-new", await newHotResp.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.NotFound, traversalResp.StatusCode);

            await app.StopAsync();
        }
        finally
        {
            try { Directory.Delete(pluginsDir, true); } catch { }
        }
    }

    private static async Task SeedPluginStaticAssetAsync(
        string pluginsDir,
        string folderName,
        string dllName,
        string assetName,
        string assetContent)
    {
        var dir = Path.Combine(pluginsDir, folderName);
        Directory.CreateDirectory(Path.Combine(dir, "wwwroot"));
        await File.WriteAllTextAsync(Path.Combine(dir, dllName), "");
        await File.WriteAllTextAsync(Path.Combine(dir, "wwwroot", assetName), assetContent);
    }
}

using System;
using System.IO;
using ACLPlugins.Runtime.Services;
using Xunit;

namespace ACLPlugins.PluginLoad.Tests;

public class PluginStyleCatalogTests
{
    [Fact]
    public void DiscoverHrefs_IncludesEnabledPluginStyles_AndSkipsDisabledPlugins()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "acl-style-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            CreateFakePluginAssets(tempRoot, "Workflows", "ACLPlugins.Workflows");
            CreateFakePluginAssets(tempRoot, "Core.Users", "ACLPlugins.Core.Users");

            PluginStateFile.SetDisabled(tempRoot, "Workflows", disabled: true);

            var hrefs = PluginStyleCatalog.DiscoverHrefs(tempRoot);

            Assert.Contains(hrefs, h => h.StartsWith("/_content/ACLPlugins.Core.Users/ACLPlugins.Core.Users.styles.css?v=", StringComparison.Ordinal));
            Assert.Contains(hrefs, h => h.StartsWith("/_content/ACLPlugins.Core.Users/css/module.css?v=", StringComparison.Ordinal));
            Assert.DoesNotContain(hrefs, h => h.Contains("ACLPlugins.Workflows", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void DiscoverHrefs_SkipsInternalDirectories_AndResolvesOwningPluginAssemblyOverDependencies()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "acl-style-edge-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Internal directories created during rollback/uninstall must never inject styles
            CreateFakePluginAssets(tempRoot, ".temp_old_Workflows", "ACLPlugins.Workflows");
            CreateFakePluginAssets(tempRoot, ".trash", "ACLPlugins.TrashProbe");
            CreateFakePluginAssets(tempRoot, ".history", "ACLPlugins.HistoryProbe");

            // Plugin dir containing an alphabetically earlier dependency DLL (ACLPlugins.Notifications.Abstractions.dll)
            // plus a custom non-ACLPlugins prefixed plugin
            CreateFakePluginAssets(tempRoot, "Notifications", "ACLPlugins.Notifications");
            File.WriteAllBytes(
                Path.Combine(tempRoot, "Notifications", "ACLPlugins.Notifications.Abstractions.dll"),
                Array.Empty<byte>());

            CreateFakePluginAssets(tempRoot, "Partner.Mes", "Partner.Mes");

            var hrefs = PluginStyleCatalog.DiscoverHrefs(tempRoot);

            Assert.DoesNotContain(hrefs, h => h.Contains("Workflows", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(hrefs, h => h.Contains("TrashProbe", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(hrefs, h => h.Contains("HistoryProbe", StringComparison.OrdinalIgnoreCase));

            Assert.Contains(hrefs, h => h.StartsWith("/_content/ACLPlugins.Notifications/css/module.css?v=", StringComparison.Ordinal));
            Assert.DoesNotContain(hrefs, h => h.Contains("ACLPlugins.Notifications.Abstractions", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(hrefs, h => h.StartsWith("/_content/Partner.Mes/css/module.css?v=", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static void CreateFakePluginAssets(string pluginsRoot, string folderName, string assemblyName)
    {
        var pluginDir = Path.Combine(pluginsRoot, folderName);
        var cssDir = Path.Combine(pluginDir, "wwwroot", "css");
        Directory.CreateDirectory(cssDir);
        File.WriteAllBytes(Path.Combine(pluginDir, assemblyName + ".dll"), Array.Empty<byte>());
        File.WriteAllText(Path.Combine(pluginDir, "wwwroot", assemblyName + ".styles.css"), ".scoped {}");
        File.WriteAllText(Path.Combine(cssDir, "module.css"), ".global {}");
    }
}

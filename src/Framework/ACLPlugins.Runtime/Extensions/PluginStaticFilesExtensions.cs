using System.IO;
using System.Linq;
using ACLPlugins.Runtime.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.StaticFiles;

namespace ACLPlugins.Runtime.Extensions
{
    public static class PluginStaticFilesExtensions
    {
        public static IApplicationBuilder UsePluginStaticAssets(this IApplicationBuilder app, string pluginsDir)
        {
            if (string.IsNullOrWhiteSpace(pluginsDir))
            {
                return app;
            }

            var markerKey = $"AclPluginStaticAssets:{Path.GetFullPath(pluginsDir)}";
            if (app.Properties.ContainsKey(markerKey))
            {
                return app;
            }
            app.Properties[markerKey] = true;

            var provider = new FileExtensionContentTypeProvider();
            provider.Mappings[".vue"] = "text/plain";
            provider.Mappings[".jsx"] = "text/plain";

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PluginContentFileProvider(pluginsDir),
                RequestPath = "/_content",
                ContentTypeProvider = provider
            });

            return app;
        }

        /// <summary>
        /// 静态资源前缀。优先 ACLPlugins.{目录名}.dll，再退到 deps.json，最后才在排除框架依赖后按名称取一个。
        /// </summary>
        public static string? ResolveContentAssemblyName(string pluginDir)
        {
            var pluginName = Path.GetFileName(pluginDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(pluginName)) return null;

            foreach (var fileName in new[] { $"ACLPlugins.{pluginName}.dll", $"{pluginName}.dll" })
            {
                if (File.Exists(Path.Combine(pluginDir, fileName)))
                    return Path.GetFileNameWithoutExtension(fileName);
            }

            var deps = Directory.EnumerateFiles(pluginDir, "*.deps.json")
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (deps != null)
            {
                var candidate = Path.ChangeExtension(deps, ".dll");
                if (File.Exists(candidate))
                    return Path.GetFileNameWithoutExtension(candidate);
            }

            return Directory.EnumerateFiles(pluginDir, "*.dll")
                .Select(Path.GetFileName)
                .Where(name => name != null && IsPluginAssembly(name))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .Select(name => Path.GetFileNameWithoutExtension(name))
                .FirstOrDefault();
        }

        private static bool IsPluginAssembly(string fileName) =>
            !fileName.Contains("Host", StringComparison.OrdinalIgnoreCase)
            && !fileName.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
            && !fileName.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
            && !fileName.StartsWith("Azure.", StringComparison.OrdinalIgnoreCase)
            && !fileName.StartsWith("AWSSDK.", StringComparison.OrdinalIgnoreCase);
    }
}

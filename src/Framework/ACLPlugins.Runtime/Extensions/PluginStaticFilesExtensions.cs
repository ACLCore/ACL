using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace ACLPlugins.Runtime.Extensions
{
    public static class PluginStaticFilesExtensions
    {
        public static IApplicationBuilder UsePluginStaticAssets(this IApplicationBuilder app, string pluginsDir)
        {
            if (!Directory.Exists(pluginsDir))
            {
                return app;
            }

            var pluginDirs = Directory.GetDirectories(pluginsDir);
            
            // Set up our content type provider once
            var provider = new FileExtensionContentTypeProvider();
            provider.Mappings[".vue"] = "text/plain";
            provider.Mappings[".jsx"] = "text/plain";

            foreach (var dir in pluginDirs)
            {
                var pluginWwwRoot = Path.Combine(dir, "wwwroot");
                if (Directory.Exists(pluginWwwRoot))
                {
                    // 路由前缀必须是插件自己的程序集名，和 Shell 加载入口一致。
                    // 目录里还有 Azure / AWS 等依赖 dll，按文件系统顺序取第一个会把 /_content 指错。
                    var assemblyName = ResolveContentAssemblyName(dir);
                    if (!string.IsNullOrEmpty(assemblyName))
                    {
                        Serilog.Log.Information("[StaticFiles] Registering plugin assets: {WwwRoot} to /_content/{AssemblyName}", pluginWwwRoot, assemblyName);
                        
                        app.UseStaticFiles(new StaticFileOptions
                        {
                            FileProvider = new PhysicalFileProvider(pluginWwwRoot),
                            RequestPath = $"/_content/{assemblyName}",
                            ContentTypeProvider = provider
                        });
                    }
                }
            }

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

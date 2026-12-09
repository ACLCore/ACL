using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ACLPlugins.Runtime.Options;

namespace ACLPlugins.Runtime.Services
{
    public interface IPluginFileService
    {
        List<string> DiscoverPlugins(string directoryPath);
        string ArchivePluginToHistory(string pluginDllPath, string pluginName, string pluginVersion, string fileHash);
        List<PluginHistoryInfo> GetPluginHistory(string pluginName);
        string PluginsDir { get; }
    }

    public class PluginFileService : IPluginFileService
    {
        private readonly string _pluginsBaseDir;
        private readonly Microsoft.Extensions.Logging.ILogger<PluginFileService>? _logger;

        public string PluginsDir => _pluginsBaseDir;

        public PluginFileService(
            Microsoft.AspNetCore.Hosting.IWebHostEnvironment? env = null,
            Microsoft.Extensions.Logging.ILogger<PluginFileService>? logger = null,
            AclRuntimeOptions? options = null)
        {
            _pluginsBaseDir = (options ?? new AclRuntimeOptions()).ResolvePluginsDirectory(env?.ContentRootPath);
            _logger = logger;
        }

        public List<string> DiscoverPlugins(string directoryPath)
        {
            var dllsToLoad = new List<string>();
            if (!Directory.Exists(directoryPath)) return dllsToLoad;

            // 1. Loose plugins
            dllsToLoad.AddRange(Directory.GetFiles(directoryPath, "*.dll"));

            // 2. Extracted plugin folders
            var subDirs = Directory.GetDirectories(directoryPath)
                .Where(d => 
                {
                    var name = Path.GetFileName(d);
                    return name != ".history" && name != ".trash" && !name.StartsWith(".temp_");
                });
            foreach (var dir in subDirs)
            {
                var depsFiles = Directory.GetFiles(dir, "*.deps.json");
                string? targetDll = null;
                if (depsFiles.Any())
                {
                    foreach (var depsFile in depsFiles)
                    {
                        var potentialDll = depsFile.Replace(".deps.json", ".dll");
                        if (File.Exists(potentialDll))
                        {
                            targetDll = potentialDll;
                            break;
                        }
                    }
                }

                if (targetDll == null) targetDll = Directory.GetFiles(dir, "*.dll").FirstOrDefault();
                if (targetDll != null) dllsToLoad.Add(targetDll);
            }
            
            // Sort by last write time descending, so the newest plugin is loaded first and becomes Active
            return dllsToLoad.OrderByDescending(f => File.GetLastWriteTime(f)).ToList();
        }

        public string ArchivePluginToHistory(string pluginDllPath, string pluginName, string pluginVersion, string fileHash)
        {
            string pluginsDir = _pluginsBaseDir;
            string historyDir = Path.Combine(pluginsDir, ".history");
            Directory.CreateDirectory(historyDir);

            string rootPath = GetPluginRootPath(pluginDllPath);
            if (string.IsNullOrEmpty(rootPath)) return pluginDllPath;

            if (rootPath.StartsWith(historyDir, StringComparison.OrdinalIgnoreCase))
            {
                return pluginDllPath;
            }

            string destName = $"{pluginName}_{pluginVersion}_{fileHash}";
            string dest = Path.Combine(historyDir, destName);

            try
            {
                if (Directory.Exists(rootPath))
                {
                    if (Directory.Exists(dest)) Directory.Delete(dest, true);
                    Directory.CreateDirectory(dest);
                    
                    // Recursive copy
                    foreach (string dirPath in Directory.GetDirectories(rootPath, "*", SearchOption.AllDirectories))
                    {
                        Directory.CreateDirectory(dirPath.Replace(rootPath, dest));
                    }
                    foreach (string newPath in Directory.GetFiles(rootPath, "*.*", SearchOption.AllDirectories))
                    {
                        File.Copy(newPath, newPath.Replace(rootPath, dest), true);
                    }
                    
                    return pluginDllPath.Replace(rootPath, dest);
                }
                else if (File.Exists(rootPath))
                {
                    string destFile = dest + ".dll";
                    if (File.Exists(destFile)) File.Delete(destFile);
                    File.Copy(rootPath, destFile, true); // Change Move to Copy
                    return destFile;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error moving to history: {Message}", ex.Message);
            }

            return pluginDllPath;
        }

        private string GetPluginRootPath(string assemblyPath)
        {
            string dir = Path.GetDirectoryName(assemblyPath) ?? "";
            string pluginsDir = _pluginsBaseDir;
            string historyDir = Path.Combine(pluginsDir, ".history");

            string parentDir = Path.GetDirectoryName(dir) ?? "";
            if (parentDir.Equals(pluginsDir, StringComparison.OrdinalIgnoreCase) || 
                parentDir.Equals(historyDir, StringComparison.OrdinalIgnoreCase))
            {
                return dir;
            }
            
            if (dir.Equals(pluginsDir, StringComparison.OrdinalIgnoreCase) || 
                dir.Equals(historyDir, StringComparison.OrdinalIgnoreCase))
            {
                return assemblyPath;
            }

            return dir;
        }

        public List<PluginHistoryInfo> GetPluginHistory(string pluginName)
        {
            var list = new List<PluginHistoryInfo>();
            string historyDir = Path.Combine(_pluginsBaseDir, ".history");
            if (!Directory.Exists(historyDir)) return list;

            var dirs = Directory.GetDirectories(historyDir, $"{pluginName}_*");
            foreach (var dir in dirs)
            {
                var dirName = Path.GetFileName(dir);
                var parts = dirName.Split('_');
                if (parts.Length >= 3)
                {
                    list.Add(new PluginHistoryInfo
                    {
                        PluginName = parts[0],
                        Version = parts[1],
                        FileHash = parts[2],
                        DirectoryPath = dir,
                        ArchivedAt = Directory.GetCreationTime(dir)
                    });
                }
            }
            return list.OrderByDescending(x => x.ArchivedAt).ToList();
        }
    }
}

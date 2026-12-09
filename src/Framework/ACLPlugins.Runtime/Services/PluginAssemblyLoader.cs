using ACLPlugins.Core;
using ACLPlugins.Abstractions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace ACLPlugins.Runtime.Services
{
    public class PluginLoadResult
    {
        public string FileHash { get; set; } = "";
        public CollectibleAssemblyLoadContext LoadContext { get; set; } = null!;
        public Assembly Assembly { get; set; } = null!;
        public IModuleStartup Instance { get; set; } = null!;
        public string PluginName { get; set; } = "";
        public string PluginVersion { get; set; } = "";
    }

    public interface IPluginAssemblyLoader
    {
        List<PluginLoadResult> LoadFromPath(string pluginDllPath);
        void UnloadContext(CollectibleAssemblyLoadContext context);
    }

    public class PluginAssemblyLoader : IPluginAssemblyLoader
    {
        private readonly Microsoft.Extensions.Logging.ILogger<PluginAssemblyLoader>? _logger;

        public PluginAssemblyLoader(Microsoft.Extensions.Logging.ILogger<PluginAssemblyLoader>? logger = null)
        {
            _logger = logger;
        }

        public List<PluginLoadResult> LoadFromPath(string pluginDllPath)
        {
            if (!File.Exists(pluginDllPath))
            {
                throw new FileNotFoundException($"Plugin not found at: {pluginDllPath}");
            }

            string fileHash;
            using (var md5 = MD5.Create())
            {
                using var stream = File.OpenRead(pluginDllPath);
                fileHash = BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "");
            }

            var loadContext = new CollectibleAssemblyLoadContext(pluginDllPath);
            Assembly assembly;
            string pdbPath = Path.ChangeExtension(pluginDllPath, ".pdb");
            
            using (var fs = new FileStream(pluginDllPath, FileMode.Open, FileAccess.Read))
            {
                if (File.Exists(pdbPath))
                {
                    using (var pdbStream = new FileStream(pdbPath, FileMode.Open, FileAccess.Read))
                    {
                        assembly = loadContext.LoadFromStream(fs, pdbStream);
                    }
                }
                else
                {
                    assembly = loadContext.LoadFromStream(fs);
                }
            }

            var pluginTypes = assembly.GetTypes()
                .Where(t => typeof(IModuleStartup).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);

            var results = new List<PluginLoadResult>();

            foreach (var type in pluginTypes)
            {
                var instance = Activator.CreateInstance(type) as IModuleStartup;
                if (instance != null)
                {
                    var manifest = ManifestAttribute.Extract(assembly, type);
                    results.Add(new PluginLoadResult
                    {
                        FileHash = fileHash,
                        LoadContext = loadContext,
                        Assembly = assembly,
                        Instance = instance,
                        PluginName = manifest.Name,
                        PluginVersion = manifest.Version
                    });
                }
            }

            return results;
        }

        public void UnloadContext(CollectibleAssemblyLoadContext context)
        {
            try
            {
                context.Unload();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error unloading context: {Message}", ex.Message);
            }
        }
    }
}

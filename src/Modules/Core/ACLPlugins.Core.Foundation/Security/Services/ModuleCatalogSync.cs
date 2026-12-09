using System.Reflection;
using System.Threading.Tasks;

namespace ACLPlugins.Core.Foundation.Security.Services
{
    /// <summary>
    /// 按插件程序集同步权限目录。
    /// </summary>
    public class ModuleCatalogSync : ACLPlugins.Abstractions.IModuleCatalogSync
    {
        private readonly ModuleScanService _scanService;
        private readonly ModuleDefinitionService _definitionService;

        public ModuleCatalogSync(ModuleScanService scanService, ModuleDefinitionService definitionService)
        {
            _scanService = scanService;
            _definitionService = definitionService;
        }

        public async Task SyncAssemblyAsync(Assembly assembly)
        {
            var scanned = _scanService.ScanAssembly(assembly);
            if (scanned == null) return;

            await _definitionService.SyncScannedModuleAsync(scanned);
        }
    }
}

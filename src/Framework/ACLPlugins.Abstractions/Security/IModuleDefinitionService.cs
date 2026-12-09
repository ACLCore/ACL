using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Security.Abstractions
{
    /// <summary>
    /// 模块定义与同步服务抽象接口 (ISP/DIP 原则)
    /// </summary>
    public interface IModuleDefinitionService
    {
        Task SyncAllModulesAsync(List<ScannedModuleInfo> scannedModules);
    }
}

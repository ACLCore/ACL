using System.Reflection;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions
{
    /// <summary>
    /// 将插件程序集中的 Manifest / 视图 / 按钮同步到 SysModule 目录表。
    /// 由各插件加载时按程序集调用，避免 Host 启动全量扫描写库。
    /// </summary>
    public interface IModuleCatalogSync
    {
        /// <summary>
        /// 同步指定插件程序集。无 Manifest 时跳过。
        /// </summary>
        Task SyncAssemblyAsync(Assembly assembly);
    }
}

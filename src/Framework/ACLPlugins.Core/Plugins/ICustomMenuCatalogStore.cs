using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 侧栏导航目录持久化（隐式应用根 + 可见一级节点；由 Core.Menus 提供实现并建表）。
    /// 侧栏、标签页在 Blazor 渲染线程上调用：只能 await，同步等结果会和数据库驱动的续体互相等死。
    /// </summary>
    public interface ICustomMenuCatalogStore
    {
        /// <summary>只读加载；不做写库。结构规范化仅在内存中完成。</summary>
        Task<List<MenuNode>> LoadAsync();

        /// <summary>
        /// 启动时调用：空库播种；可选按 AutoRegisterMenus 合并模块默认侧栏项；有变更则写回。
        /// </summary>
        /// <param name="autoRegisterMenus">总开关；为 false 时不合并贡献。</param>
        /// <param name="registrations">已按子开关过滤后的登记项（可空）。</param>
        Task EnsureSeededAsync(bool autoRegisterMenus = true, IEnumerable<MenuRegistration>? registrations = null);

        Task SaveAsync(List<MenuNode> tree);
    }
}

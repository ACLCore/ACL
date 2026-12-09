using System.Collections.Generic;

using ACLPlugins.Security;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 菜单配置中心的「可用业务模块」数据源（由 Runtime 基于已加载插件提供）。
    /// </summary>
    public interface IMenuModuleSource
    {
        IReadOnlyList<PluginMenuDeclaration> GetAvailableModules();

        /// <summary>
        /// 当前已加载插件实际提供的页面地址（资源声明 + IMenuRegistrar 登记），已规范化。
        /// 侧栏用它判断菜单里的页面还在不在：插件卸了，菜单配置留在库里，但页面不再显示。
        /// </summary>
        IReadOnlySet<string> GetServedPaths()
        {
            var set = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var m in GetAvailableModules())
            {
                var p = CustomMenuCatalog.NormalizePath(m.Path);
                if (!string.IsNullOrEmpty(p)) set.Add(p);
            }
            return set;
        }
    }

    public class PluginMenuDeclaration
    {
        /// <summary>资源编码（写入菜单 Code）。</summary>
        public string Code { get; set; } = "";

        public string Title { get; set; } = "";
        public string Path { get; set; } = "";
        public string IconClass { get; set; } = "bi bi-puzzle-fill";
        public string PluginName { get; set; } = "";
        public Permission? RequiredPermission { get; set; }
    }

    public class MenuNode
    {
        /// <summary>菜单编码；超级根为 <see cref="CustomMenuCatalog.SuperRootCode"/>。</summary>
        public string? Code { get; set; }

        /// <summary>标题（模块原名；拖入时写入）。</summary>
        public string Title { get; set; } = "";

        /// <summary>显示名（用户配置；侧栏优先用此值）。</summary>
        public string DisplayName { get; set; } = "";

        /// <summary>描述（可选说明）。</summary>
        public string Description { get; set; } = "";

        public string Path { get; set; } = ""; // Empty means it's a folder
        public string IconClass { get; set; } = "bi bi-folder-fill";
        public bool Expanded { get; set; } = true;

        /// <summary>系统内置节点（如隐式应用根 / 受保护系统页），不可删除。</summary>
        public bool IsSystem { get; set; }

        /// <summary>查看该页所需权限码；空则侧栏按路径匹配模块 View 权限。</summary>
        public string PermissionCode { get; set; } = "";

        public List<MenuNode> Children { get; set; } = new();

        /// <summary>侧栏实际显示：有 DisplayName 用 DisplayName，否则用 Title（按当前 UICulture 翻译）。</summary>
        public string ResolvedTitle =>
            string.IsNullOrWhiteSpace(DisplayName)
                ? ACLPlugins.Abstractions.Localization.UiText.T(Title)
                : DisplayName;
    }
}

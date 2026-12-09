using System.Collections.Generic;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 模块向侧栏登记默认菜单项（由 AutoRegisterMenus 在启动时按需合并进 SYS_MENU）。
    /// </summary>
    public interface IMenuRegistrar
    {
        /// <summary>
        /// 本插件是否允许自动登记侧栏（来自 config.json 的 menu.autoRegisterMenus，缺省 true）。
        /// </summary>
        bool AutoRegisterMenus { get; }

        IEnumerable<MenuRegistration> GetMenus();

        /// <summary>
        /// 本插件当前提供的全部页面地址，不受 <see cref="AutoRegisterMenus"/> 开关影响。
        /// 开关只决定要不要自动写进菜单库；页面在不在，由这里说了算。
        /// </summary>
        IEnumerable<string> GetServedPaths()
        {
            foreach (var item in GetMenus())
            {
                if (!string.IsNullOrWhiteSpace(item.Path)) yield return item.Path;
            }
        }
    }

    /// <summary>
    /// 一条默认侧栏菜单登记。
    /// </summary>
    public sealed class MenuRegistration
    {
        /// <summary>稳定编码；已存在则跳过，不覆盖。</summary>
        public string Code { get; init; } = "";

        public string Title { get; init; } = "";

        /// <summary>父节点 Code；空或应用根则挂到应用根下。</summary>
        public string? ParentCode { get; init; }

        /// <summary>路由；空表示文件夹。</summary>
        public string Path { get; init; } = "";

        public string IconClass { get; init; } = "fluent:folder-24-regular";

        public string PermissionCode { get; init; } = "";

        public int SortOrder { get; init; }

        public bool IsSystem { get; init; }

        public bool Expanded { get; init; } = true;

        /// <summary>
        /// 本条是否参与自动注册侧栏菜单。
        /// 与总开关 <see cref="MenuOptions.AutoRegisterMenus"/> 同名；最终为「总 AND 子」。
        /// </summary>
        public bool AutoRegisterMenus { get; init; } = true;
    }
}

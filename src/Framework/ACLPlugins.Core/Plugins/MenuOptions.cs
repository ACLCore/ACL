namespace ACLPlugins.Core
{
    /// <summary>
    /// 侧栏菜单相关配置（对应 appsettings 的 Menu 节）。
    /// </summary>
    public sealed class MenuOptions
    {
        public const string SectionName = "Menu";

        /// <summary>
        /// 启动时是否将各模块声明的默认侧栏菜单项合并进 SYS_MENU。
        /// true：仅插入尚不存在的 Code，不覆盖用户已保存的节点。
        /// false：不自动挂侧栏；仍可在菜单配置中心手动拖入。
        /// 与 <see cref="MenuRegistration.AutoRegisterMenus"/> 同名；最终为「总开关 AND 子开关」。
        /// </summary>
        public bool AutoRegisterMenus { get; set; } = true;
    }
}

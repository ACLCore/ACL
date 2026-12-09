namespace ACLPlugins.Core.PageConfig
{
    /// <summary>
    /// 页面业务配置常量定义
    /// </summary>
    public static class PageConfigConstants
    {
        public const string DrawerCommandCode = "PageConfigDrawer";
        public const string DrawerCommandLabel = "页面配置";
        public const string DrawerCommandIcon = "fluent:settings-24-regular";
        public const string DrawerCommandScriptUrl = "/_content/ACLPlugins.Core.Foundation/commands/PageConfigDrawerCommand.js";
        public const string DialogUrl = "/_content/ACLPlugins.Core.Foundation/dialogs/PageConfigDialog.vue";

        /// <summary>业务页「页面配置」按钮的动作名。完整码是 <c>CMD.{模块}.{页面}.PageSettings</c>。</summary>
        public const string SettingsAction = "PageSettings";

        // 配置类型常量
        public const string TypeNumberRule = "NumberRule";
        public const string TypeEnable = "Enable";
        public const string TypePrintTemplate = "PrintTemplate";
        public const string TypeCustom = "Custom";
    }
}

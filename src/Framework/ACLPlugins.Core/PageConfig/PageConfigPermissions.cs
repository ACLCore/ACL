using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.PageConfig
{
    /// <summary>
    /// 业务页「页面配置」权限：<c>CMD.{模块}.{页面}.PageSettings</c>。
    /// 每个声明了 <c>UsePageConfig</c> 的页面各有一条，不共用。
    /// </summary>
    public static class PageConfigPermissions
    {
        public static string For(string? module, string? resource)
            => PermissionCodes.ForAction(module, resource, PageConfigConstants.SettingsAction);

        /// <summary>Build 结束、ViewCode 已确定后调用，写上按钮权限并登记到注册中心。</summary>
        public static void Stamp(EntityViewMeta meta)
        {
            if (meta == null) return;
            var drawer = meta.Commands.Find(c => c.Code == PageConfigConstants.DrawerCommandCode);
            if (drawer == null || string.IsNullOrWhiteSpace(meta.PageCode)) return;

            var resource = string.IsNullOrWhiteSpace(meta.ViewCode) ? meta.EntityName : meta.ViewCode;
            var module = string.IsNullOrWhiteSpace(meta.ModuleKey) ? PermissionCodes.ModuleRuntime : meta.ModuleKey;
            var code = For(module, resource);
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(resource)) return;

            drawer.PermissionCode = code;
            drawer.Description = "只控制当前页面的页面设置。";
            PageConfigRegistry.BindPermission(meta.PageCode, resource, code);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Core;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>
    /// 将持久化模块目录裁剪为当前用户可见菜单（跳过 Api 资源，按权限过滤页面与按钮）。
    /// </summary>
    public static class AuthorizedMenuComposer
    {
        public static IReadOnlyList<object> Compose(
            IReadOnlyList<ModuleCatalogModuleDto> tree,
            ISet<string> grantedPerms,
            bool isAdmin)
        {
            ArgumentNullException.ThrowIfNull(tree);
            ArgumentNullException.ThrowIfNull(grantedPerms);

            var authorizedModules = new List<object>();

            foreach (var mod in tree.Where(m => m.IsEnabled))
            {
                var accessiblePages = new List<object>();

                foreach (var page in mod.PageViews.Where(v =>
                             !string.Equals(v.ResourceKind, "Api", StringComparison.OrdinalIgnoreCase)
                             && !string.Equals(v.ResourceKind, "Ai", StringComparison.OrdinalIgnoreCase)
                             && !string.Equals(v.ResourceKind, "Part", StringComparison.OrdinalIgnoreCase)))
                {
                    bool hasViewPerm = isAdmin || page.Buttons.Any(b =>
                        b.ButtonCode.EndsWith(".View", StringComparison.OrdinalIgnoreCase) &&
                        PermissionCodes.GrantedContains(grantedPerms, b.ButtonCode));

                    if (!hasViewPerm && !isAdmin)
                    {
                        hasViewPerm = page.Buttons.Any(b => PermissionCodes.GrantedContains(grantedPerms, b.ButtonCode));
                    }

                    if (!hasViewPerm) continue;

                    var allowedButtons = page.Buttons
                        .Where(b => isAdmin || PermissionCodes.IsActionVisible(b.ButtonCode, grantedPerms))
                        .Select(b => new
                        {
                            b.ButtonCode,
                            buttonName = b.DisplayName,
                            icon = "button"
                        })
                        .ToList();

                    accessiblePages.Add(new
                    {
                        pageCode = page.ViewCode,
                        pageTitle = page.DisplayName,
                        routeUrl = ViewMenuPaths.Qualify(PermissionCodes.NormalizeModule(mod.ModuleCode), $"/view/{page.ViewCode}"),
                        icon = "page",
                        buttons = allowedButtons
                    });
                }

                if (accessiblePages.Count == 0) continue;

                authorizedModules.Add(new
                {
                    moduleCode = mod.ModuleCode,
                    moduleName = mod.DisplayName,
                    category = "业务模块",
                    icon = "module",
                    pages = accessiblePages
                });
            }

            return authorizedModules;
        }
    }
}

using System.Collections.Generic;
using ACLPlugins.Core;

namespace ACLPlugins.Core.Menus
{
    /// <summary>
    /// 菜单配置中心资源：声明 View / Manage 权限点（默认由管理员角色持有 * / IsAdmin）。
    /// </summary>
    public class MenusAppResources : IAppResourceProvider
    {
        public IEnumerable<AppResource> GetResources()
        {
            return new List<AppResource>
            {
                new AppResource
                {
                    Code = "MenuBuilder",
                    Name = "菜单配置中心",
                    Category = "系统配置",
                    MenuIcon = "fluent:navigation-24-regular",
                    Path = "/menu-builder",
                    PageType = PageType.BlazorPage,
                    CustomActions =
                    {
                        new PageAction("View", "查看菜单配置"),
                        new PageAction("Manage", "编排并保存菜单")
                    }
                }
            };
        }
    }
}

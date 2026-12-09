using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Abstractions;
using ACL.SharedEntities;

namespace ACLPlugins.ModuleManager
{
    public class ModuleAppResources : IAppResourceProvider
    {
        public IEnumerable<AppResource> GetResources()
        {
            return new List<AppResource>
            {
                new AppResource
                {
                    Code = "SysModule",
                    Name = "模块定义",
                    Category = "插件模块管理",
                    MenuIcon = "fluent:bi bi-diagram-3",
                    Path = "/view/SysModule",
                    EntityType = typeof(SysModule)
                },
                new AppResource
                {
                    Code = "SysPageView",
                    Name = "页面视图管理",
                    Category = "插件模块管理",
                    MenuIcon = "fluent:bi bi-window",
                    EntityType = typeof(SysPageView)
                },
                new AppResource
                {
                    Code = "SysViewCommand",
                    Name = "操作按钮管理",
                    Category = "插件模块管理",
                    MenuIcon = "fluent:bi bi-hand-index",
                    EntityType = typeof(SysViewCommand)
                }
            };
        }
    }
}

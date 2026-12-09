using System;
using ACL.SharedEntities;
using ACLPlugins.Abstractions;
using ACLPlugins.Core;
using ACLPlugins.Core.Menus.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Menus
{
    public class MenusModule : ModuleStartup
    {
        public override int Order => 5;

        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAppResourceProvider, MenusAppResources>();
            AddMenuRegistrar<MenusMenuRegistrar>(services);
            services.AddSingleton<ICustomMenuCatalogStore, CustomMenuCatalogStore>();
        }

        public override void Configure(IServiceProvider serviceProvider)
        {
            // 本模块自建 SYS_MENU（一行一节点），不依赖其它模块
            InitTablesIfEnabled(serviceProvider, typeof(SysMenu));
            MenuCatalogSeeder.SeedIfNeededAsync(serviceProvider).GetAwaiter().GetResult();
        }
    }
}

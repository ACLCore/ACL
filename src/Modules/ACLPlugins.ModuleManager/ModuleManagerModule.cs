using System;
using Microsoft.Extensions.DependencyInjection;
using ACLPlugins.Core;
using ACLPlugins.Abstractions;

namespace ACLPlugins.ModuleManager
{
    public class ModuleManagerModule : ModuleStartup
    {
        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAppResourceProvider, ModuleAppResources>();
            AddMenuRegistrar<ModuleManagerMenuRegistrar>(services);
        }
    }
}

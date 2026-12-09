using System;
using ACL.SharedEntities;
using ACLPlugins.Abstractions;
using ACLPlugins.Commands;
using ACLPlugins.Core;
using ACLPlugins.Data;
using ACLPlugins.Material.Services;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Material
{
    public class MaterialModule : ModuleStartup
    {
        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAppResourceProvider, MaterialAppResources>();
            AddMenuRegistrar<MaterialMenuRegistrar>(services);



            services.AddCommandHandler<ACLPlugins.Material.Commands.ApproveItemHandler>();
            services.AddCommandHandler<ACLPlugins.Material.Commands.OpenMaterialAuditTabHandler>();
        }

        public override void Configure(IServiceProvider serviceProvider)
        {
            InitTablesIfEnabled(serviceProvider,
                typeof(MItemCategory),
                typeof(MItem),
                typeof(MItemPropertyDefinition),
                typeof(MItemPropertyValue));
            if (ShouldInitTables() && serviceProvider != null)
            {
                using var scope = serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetService<ISqlSugarClient>();
                if (db != null)
                {
                    ACLPlugins.Data.Dialects.SchemaBuilder.CreateIndex(db, "MAT_MITEM_PROP_VALUE", "IX_MAT_MITEM_PROP_VALUE_MItemId", "MItemId");
                    ACLPlugins.Data.Dialects.SchemaBuilder.CreateIndex(db, "MAT_MITEM_CATEGORY", "IX_MAT_MITEM_CATEGORY_IdPath", "IdPath");
                    ACLPlugins.Data.Dialects.SchemaBuilder.CreateIndex(db, "MAT_MITEM_CATEGORY", "IX_MAT_MITEM_CATEGORY_ParentId", "ParentId");
                }
            }
            MItemCategorySeeder.SeedIfEmptyAsync(serviceProvider).GetAwaiter().GetResult();
        }
    }
}

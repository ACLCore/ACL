using ACL.SharedEntities;
using ACLPlugins.Abstractions;
using ACLPlugins.Core;
using ACLPlugins.Data;
using ACLPlugins.SupplierManager.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using SqlSugar;

namespace ACLPlugins.SupplierManager
{
    public class SupplierManagerModule : ModuleStartup
    {
        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAppResourceProvider, SupplierAppResources>();
            AddMenuRegistrar<SupplierMenuRegistrar>(services);


        }

        public override void Configure(IServiceProvider serviceProvider)
        {
            InitTablesIfEnabled(serviceProvider,
                typeof(Supplier),
                typeof(SupplierAddress),
                typeof(SupplierMaterial));

            if (!ShouldInitTables() || serviceProvider == null) return;

            using var scope = serviceProvider.CreateScope();
            var db = scope.ServiceProvider.GetService<ISqlSugarClient>();
            if (db == null) return;

            ACLPlugins.Data.Dialects.SchemaBuilder.CreateIndex(db, "CSM_SUPPLIER_ITEM", "IX_CSM_SUPPLIER_ITEM_MItemId", "MItemId");
            DropLegacyTables(db);
        }

        private static void DropLegacyTables(ISqlSugarClient db)
        {
            try
            {
                db.Ado.ExecuteCommand("DROP TABLE IF EXISTS SupplierMaterial");
                db.Ado.ExecuteCommand("DROP TABLE IF EXISTS SupplierAddress");
                db.Ado.ExecuteCommand("DROP TABLE IF EXISTS Supplier");
            }
            catch
            {
                // 忽略：库类型不支持该语法时跳过
            }
        }
    }
}

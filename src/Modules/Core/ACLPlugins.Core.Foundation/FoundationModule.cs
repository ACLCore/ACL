using System.Threading.Tasks;
using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ACLPlugins.Core;
using ACLPlugins.Core.Foundation.MetadataEngine.Services;
using ACLPlugins.Core.Foundation.Security.Services;
using ACLPlugins.Security;
using ACLPlugins.Core.Framework;
using ACLPlugins.Abstractions;
using ACLPlugins.Commands;
using ACLPlugins.Data;
using ACL.SharedEntities;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Content;
using ACLPlugins.Core.Content;
using ACLPlugins.Core.Foundation.CodeRule.Services;
using ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms;
using ACLPlugins.Core.Foundation.CodeRule.Services.Transforms;
using ACLPlugins.Core.Foundation.Seeding;
using ACLPlugins.Core.Foundation.SystemSettings.Models;
using ACLPlugins.Core.Foundation.PageConfig.Services;
using ACLPlugins.Core.Foundation.PageConfig.Commands;
using ACLPlugins.Abstractions.PageConfig;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ACLPlugins.Core.Time;

namespace ACLPlugins.Core.Foundation
{
    public class FoundationModule : ModuleStartup
    {
        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddMemoryCache();
            services.AddContentManagement();
            services.AddSiteTimeZone();
            services.AddScoped<IAppResourceProvider, FoundationAppResources>();
            AddMenuRegistrar<FoundationMenuRegistrar>(services);
            services.AddSingleton<ModuleScanService>();
            services.AddScoped<ModuleDefinitionService>();
            services.AddScoped<IModuleCatalogAdmin, ModuleCatalogAdminService>();
            services.AddScoped<IModuleCatalogSync, ModuleCatalogSync>();
            services.AddSingleton<IPermissionCatalog, PermissionCatalogService>();
            services.AddScoped<IDynamicDataService, DynamicDataService>();
            services.AddScoped<ISequenceProvider, DbSequenceProvider>();
            services.AddScoped<CodeRuleService>();
            services.AddScoped<ACLPlugins.Data.Operations.Pipeline.IEntitySavedObserver, CodeRuleCacheObserver>();
            services.AddScoped<ICodeRuleAlgorithmCatalog, CodeRuleAlgorithmCatalog>();
            services.AddScoped<ICodeSegmentTransformCatalog, CodeSegmentTransformCatalog>();
            services.AddTransient<ICodeRuleAlgorithm, FixedTextAlgorithm>();
            services.AddTransient<ICodeRuleAlgorithm, TimeAlgorithm>();
            services.AddTransient<ICodeRuleAlgorithm, SequenceAlgorithm>();
            services.AddTransient<ICodeRuleAlgorithm, EntityFieldAlgorithm>();
            services.AddTransient<ICodeRuleAlgorithm, Gs1CheckAlgorithm>();
            services.AddTransient<ICodeRuleAlgorithm, LuhnCheckAlgorithm>();
            services.AddTransient<ICodeRuleAlgorithm, Iso7064Mod37_36CheckAlgorithm>();
            services.AddTransient<ICodeSegmentTransform, CaseTransform>();
            services.AddTransient<ICodeSegmentTransform, TakeTransform>();
            services.AddTransient<ICodeSegmentTransform, PadTransform>();
            services.AddTransient<ICodeSegmentTransform, ReplaceTransform>();
            services.TryAddSingleton<ACLPlugins.Core.Foundation.PageConfig.Services.PageConfigVersionStore>();
            services.TryAddScoped<IPageConfigService, PageConfigService>();
            foreach (var provider in FileStorage.BuiltinFileStorageProviders.All)
                services.AddSingleton<IFileStorageProvider>(provider);
            services.AddSingleton<Attachments.IAttachmentAccessTicketService, Attachments.AttachmentAccessTicketService>();
            services.AddSingleton<FileStorage.FileStorageSecretProtector>();
            services.AddSingleton<FileStorage.FileStorageSettings>();
            services.AddSingleton<FileStorage.IFileStorageSettings>(sp =>
                sp.GetRequiredService<FileStorage.FileStorageSettings>());
            services.AddSingleton<IFileStoreRegistry, FileStorage.FileStoreRegistry>();
            services.AddSingleton<IFileStore>(sp =>
                new FileStorage.SwitchingFileStore(sp.GetRequiredService<IFileStoreRegistry>()));

            services.AddScoped<ACLPlugins.Core.Foundation.Content.Services.ContentDefinitionCatalog>();
            services.AddScoped<ACLPlugins.Data.Security.IEntityRowFilter<ACL.SharedEntities.SysAttachment>, ACLPlugins.Core.Foundation.Attachments.AttachmentRowFilter>();





            services.AddContentPart<GeneralSiteSettings>().AsSiteSettings("基础设置", "公司信息、系统名称、LOGO与语言格式");
            services.AddContentPart<SiteTimeSettings>().AsSiteSettings("系统时区", "显示与按时间查询用的时区");
        }

        public override void Configure(IServiceProvider serviceProvider)
        {
            InitTablesIfEnabled(serviceProvider,
            [
                typeof(ACL.SharedEntities.CodeRule),
                typeof(ACL.SharedEntities.CodeRuleDetail),
                typeof(ACL.SharedEntities.SequenceCounter),
                typeof(ACL.SharedEntities.PageConfig.PageConfig),
                typeof(SysUserTableConfig),
                ..ModuleDefinitionService.CatalogTables,
                typeof(SysPermGrant),
                typeof(SysRole),
                typeof(SysUserOrg),
                typeof(AppDocument),
                typeof(ContentCatalogRecord),
                typeof(ContentGroupRecord),
                typeof(ContentTypeRecord),
                typeof(ContentFieldRecord),
                typeof(ContentPartRecord),
                typeof(ContentTypePartRecord),
                typeof(ContentItemRecord),
                typeof(ContentValueRecord),
                typeof(SysAttachment),
                typeof(MeasureUnit),
                typeof(ACL.SharedEntities.Taxonomy),
                typeof(TaxonomyTerm)
            ]);

            if (ShouldInitTables())
            {
                using var scope = serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<SqlSugar.ISqlSugarClient>();
                ContentSchema.Ensure(db, scope.ServiceProvider.GetService<Microsoft.Extensions.Logging.ILoggerFactory>()?.CreateLogger("ACLPlugins.Content.Schema"));
            }

            
            SeedAsync(serviceProvider, GetPluginDirectory()).GetAwaiter().GetResult();
        }

        private static async Task SeedTaxonomiesAsync(IServiceProvider serviceProvider, string pluginDirectory)
        {
            await TaxonomySeeder.SeedFromConfigAsync(serviceProvider, pluginDirectory);
            var root = Directory.GetParent(pluginDirectory)?.FullName;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            foreach (var dir in Directory.GetDirectories(root))
            {
                if (string.Equals(dir, pluginDirectory, StringComparison.OrdinalIgnoreCase)) continue;
                if (!File.Exists(Path.Combine(dir, "config.json"))) continue;
                await TaxonomySeeder.SeedFromConfigAsync(serviceProvider, dir);
            }
        }

        private static async Task SeedAsync(IServiceProvider serviceProvider, string pluginDirectory)
        {
            await Seeding.SeedTable.RunAsync(serviceProvider, [typeof(MeasureUnit)], MeasureUnitSeeder.SeedIfEmptyAsync);
            await Seeding.SeedTable.RunAsync(serviceProvider,
                [typeof(global::ACL.SharedEntities.CodeRule), typeof(CodeRuleDetail)], CodeRuleSeeder.SeedIfEmptyAsync);
            await Seeding.SeedTable.RunAsync(serviceProvider,
                [typeof(global::ACL.SharedEntities.ContentTypeRecord), typeof(global::ACL.SharedEntities.ContentItemRecord)], SupplierTypeSeeder.SeedIfMissingAsync);
            await Seeding.SeedTable.RunAsync(serviceProvider,
                [typeof(global::ACL.SharedEntities.ContentTypeRecord), typeof(global::ACL.SharedEntities.ContentItemRecord)],
                CodeRuleCategorySeeder.SeedIfMissingAsync);
            await Seeding.SeedTable.RunAsync(serviceProvider,
                [typeof(ACL.SharedEntities.Taxonomy), typeof(TaxonomyTerm)],
                sp => SeedTaxonomiesAsync(sp, pluginDirectory));
        }
    }
}

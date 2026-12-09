using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Handlers;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Content.Handlers;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Content.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ACLPlugins.Core.Content
{
    public static class ContentManagementServiceCollectionExtensions
    {
        /// <summary>
        /// 内容内核：定义文档、内容项管理、作用域设置、内建字段类型与校验。
        /// 由 Foundation 模块调用一次；其他模块只需 AddContentPart / AddContentHandler。
        /// </summary>
        public static IServiceCollection AddContentManagement(this IServiceCollection services)
        {
            services.AddOptions();
            services.AddMemoryCache();

            services.AddContentField<TextField>();
            services.AddContentField<NumericField>();
            services.AddContentField<BooleanField>();
            services.AddContentField<DateTimeField>();
            services.AddContentField<EnumField>();
            // 引用/分类仍可运行已有定义；管理界面不再提供新增（见 ContentDefinitionService.AdminFieldTypes）
            services.AddContentField<ContentPickerField>();
            services.AddContentField<DictPickerField>();
            services.AddContentField<EntityPickerField>();
            services.AddContentField<TaxonomyField>();

            services.TryAddScoped<IContentDefinitionStore, DatabaseContentDefinitionStore>();
            services.TryAddScoped<IContentDefinitionManager, ContentDefinitionManager>();
            services.TryAddScoped<ContentDefinitionService>();

            services.TryAddSingleton<ContentTypeActivators>();
            services.TryAddScoped<ContentHandlerResolver>();

            // 协调器先补部件，校验器再看部件，顺序不能反
            services.AddContentHandler<ContentPartHandlerCoordinator>();
            services.AddContentHandler<DefaultContentValidationHandler>();

            services.TryAddScoped<IContentManager, DefaultContentManager>();
            services.TryAddScoped<IContentIndexRebuilder, ContentIndexRebuilder>();
            services.TryAddScoped<Ui.ContentUiMetaBuilder>();

            services.TryAddScoped<ISiteSettingsService, SiteSettingsService>();

            return services;
        }
    }
}

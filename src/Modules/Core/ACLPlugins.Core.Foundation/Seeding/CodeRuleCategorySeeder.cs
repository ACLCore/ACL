using System;
using System.Threading.Tasks;
using ACLPlugins.Content;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.Seeding
{
    /// <summary>
    /// 内置字典「编码规则类别」。字典里从没有过数据（软删行也算有过）时写入初始项，之后由管理员在模型数据中维护。
    /// </summary>
    public static class CodeRuleCategorySeeder
    {
        public const string ContentType = "CodeRuleCategory";

        private static readonly (string Code, string Name)[] Items =
        {
            ("Common", "通用"),
            ("Barcode", "产品条码"),
            ("Label", "物料标签"),
            ("Packing", "包装规则"),
            ("WorkOrder", "工单规则"),
            ("ResidentBill", "驻厂检验单规则"),
            ("IqcBill", "来料检验单规则"),
            ("Equipment", "设备规则"),
            ("FlowCard", "流程卡"),
            ("Entity", "实体编码"),
            ("Other", "其它")
        };

        public static async Task SeedIfMissingAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<SqlSugar.ISqlSugarClient>();
            var definitions = sp.GetRequiredService<IContentDefinitionManager>();
            if (await definitions.LoadTypeDefinitionAsync(ContentType) == null)
                await Seeding.SeedTable.WriteAsync<global::ACL.SharedEntities.ContentTypeRecord>(db,
                    () => sp.GetRequiredService<ContentDefinitionService>()
                        .EnsureDictionaryAsync(ContentType, "编码规则类别", "编码规则主数据的规则类别"));

            bool any;
            using (ACLPlugins.Security.DataAuthContext.LoadAll("启动种子：判断编码规则类别字典是否有过数据（含软删行）"))
                any = await db.Queryable<global::ACL.SharedEntities.ContentItemRecord>().ClearFilter<ISoftDelete>()
                    .AnyAsync(r => r.ContentType == ContentType);
            if (any) return;
            await Seeding.SeedTable.WriteAsync<global::ACL.SharedEntities.ContentItemRecord>(db,
                () => InsertItemsAsync(sp.GetRequiredService<IContentManager>()));
        }

        private static async Task InsertItemsAsync(IContentManager content)
        {
            foreach (var (code, name) in Items)
            {
                var item = await content.NewAsync(ContentType);
                item.Code = code;
                item.Name = name;
                item.OrgId = ACLPlugins.Security.OrgScope.Global;
                await content.CreateAsync(item);
            }
        }
    }
}

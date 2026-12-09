using System;
using ACLPlugins.Data;
using System.Threading.Tasks;
using ACLPlugins.Content;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.Seeding
{
    /// <summary>
    /// 内置字典「供应商类型」。字典里从没有过数据（软删行也算有过）时写入初始项，之后由管理员维护，删掉的不会再补回。
    /// </summary>
    public static class SupplierTypeSeeder
    {
        public const string ContentType = "SupplierType";

        private static readonly (string Code, string Name)[] Items =
        {
            ("MFG", "制造商"),
            ("DIST", "分销商"),
            ("SVC", "服务商"),
            ("OTHER", "其他")
        };

        public static async Task SeedIfMissingAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<SqlSugar.ISqlSugarClient>();
            var definitions = sp.GetRequiredService<IContentDefinitionManager>();
            if (await definitions.LoadTypeDefinitionAsync(ContentType) == null)
                await Seeding.SeedTable.WriteAsync<global::ACL.SharedEntities.ContentTypeRecord>(db,
                    () => sp.GetRequiredService<ContentDefinitionService>().EnsureDictionaryAsync(ContentType, "供应商类型", "供应商分类"));

            bool any;
            using (ACLPlugins.Security.DataAuthContext.LoadAll("启动种子：判断供应商类型字典是否有过数据（含软删行）"))
                any = await db.Queryable<global::ACL.SharedEntities.ContentItemRecord>().ClearFilter<ISoftDelete>()
                    .AnyAsync(r => r.ContentType == ContentType);
            if (any) return;
            await Seeding.SeedTable.WriteAsync<global::ACL.SharedEntities.ContentItemRecord>(db, () => InsertItemsAsync(sp.GetRequiredService<IContentManager>()));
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

        public static async Task SeedAsync(IContentDefinitionManager definitions, ContentDefinitionService admin, IContentManager content)
        {
            if (await definitions.LoadTypeDefinitionAsync(ContentType) != null) return;

            await admin.EnsureDictionaryAsync(ContentType, "供应商类型", "供应商分类");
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

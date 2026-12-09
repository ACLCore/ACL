using ACLPlugins.Content.Metadata.Builders;

namespace ACLPlugins.Content.Metadata
{
    /// <summary>
    /// 内容定义的读写入口。Get* 返回缓存的不可变定义；Load* 每次从文档重建，供修改后 Store* 回写。
    /// </summary>
    public interface IContentDefinitionManager
    {
        Task<IReadOnlyList<ContentTypeDefinition>> ListTypeDefinitionsAsync();
        Task<IReadOnlyList<ContentPartDefinition>> ListPartDefinitionsAsync();

        Task<ContentTypeDefinition?> GetTypeDefinitionAsync(string name);
        Task<ContentPartDefinition?> GetPartDefinitionAsync(string name);

        Task<IReadOnlyList<ContentTypeDefinition>> LoadTypeDefinitionsAsync();
        Task<IReadOnlyList<ContentPartDefinition>> LoadPartDefinitionsAsync();
        Task<ContentTypeDefinition?> LoadTypeDefinitionAsync(string name);
        Task<ContentPartDefinition?> LoadPartDefinitionAsync(string name);

        Task StoreTypeDefinitionAsync(ContentTypeDefinition contentTypeDefinition);
        Task StorePartDefinitionAsync(ContentPartDefinition contentPartDefinition);

        Task DeleteTypeDefinitionAsync(string name);
        Task DeletePartDefinitionAsync(string name);

        /// <summary>当前定义文档的版本标识（表行 ETag），变了就说明定义改过。</summary>
        Task<string> GetIdentifierAsync();

        /// <summary>
        /// 从库里重新读定义并替换缓存，返回该类型的最新定义。请求要的 FieldId 缓存里没有时用（只重读一次）。
        /// </summary>
        Task<ContentTypeDefinition?> RefreshTypeDefinitionAsync(string name) => LoadTypeDefinitionAsync(name);
    }

    public static class ContentDefinitionManagerExtensions
    {
        /// <summary>
        /// 幂等地改一个类型定义：读可变副本 → 交给 builder → 写回。
        /// 同名类型不存在时新建，并保证类型拥有一个同名的隐式部件（管理员直接给类型加字段时就加在它上面）。
        /// </summary>
        public static async Task<ContentTypeDefinition> AlterTypeDefinitionAsync(this IContentDefinitionManager manager, string name, Action<ContentTypeDefinitionBuilder> alteration)
        {
            ArgumentNullException.ThrowIfNull(manager);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            var existing = await manager.LoadTypeDefinitionAsync(name);
            var builder = new ContentTypeDefinitionBuilder(existing ?? new ContentTypeDefinition(name, name));
            builder.Named(name);
            alteration(builder);
            var definition = builder.Build();
            await manager.StoreTypeDefinitionAsync(definition);
            return definition;
        }

        public static async Task<ContentPartDefinition> AlterPartDefinitionAsync(this IContentDefinitionManager manager, string name, Action<ContentPartDefinitionBuilder> alteration)
        {
            ArgumentNullException.ThrowIfNull(manager);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            var existing = await manager.LoadPartDefinitionAsync(name);
            var builder = new ContentPartDefinitionBuilder(existing ?? new ContentPartDefinition(name));
            builder.Named(name);
            alteration(builder);
            var definition = builder.Build();
            await manager.StorePartDefinitionAsync(definition);
            return definition;
        }

        /// <summary>按模板类名定义部件（代码部件）。</summary>
        public static Task<ContentPartDefinition> AlterPartDefinitionAsync<TPart>(this IContentDefinitionManager manager, Action<ContentPartDefinitionBuilder> alteration) where TPart : ContentPart
            => manager.AlterPartDefinitionAsync(typeof(TPart).Name, alteration);

        /// <summary>某个类型里挂接名对应的部件定义名（挂接名可能是别名）。</summary>
        public static string? ResolvePartName(this ContentTypeDefinition type, string attachmentName)
            => type.Parts.FirstOrDefault(p => string.Equals(p.Name, attachmentName, StringComparison.OrdinalIgnoreCase))?.PartDefinition.Name;
    }
}

using ACL.SharedEntities;
using ACLPlugins.Content.Metadata.Records;

namespace ACLPlugins.Core.Content.Metadata
{
    /// <summary>整份定义文档 + 它的版本标识。</summary>
    public sealed class ContentDefinitionDocument
    {
        public ContentDefinitionDocument(ContentDefinitionRecord record, string identifier)
        {
            Record = record;
            Identifier = identifier;
        }

        public ContentDefinitionRecord Record { get; }

        /// <summary>存储行 ETag；还没有文档时为 "0"。</summary>
        public string Identifier { get; }
    }

    /// <summary>定义文档的存取。模型、字段和分组在 SYS_CONTENT_* 行表里，不写 SYS_CONTENT_DOCUMENT。</summary>
    public interface IContentDefinitionStore
    {
        Task<ContentDefinitionDocument> LoadAsync();

        /// <summary>
        /// 写回 <see cref="LoadAsync"/> 读到的文档。读之后别人已经保存过（版本标识变了）时抛
        /// <see cref="ACLPlugins.Data.OptimisticConcurrencyException"/>，不覆盖别人的修改。
        /// </summary>
        Task SaveAsync(ContentDefinitionDocument document);

        /// <summary>只取版本标识，不反序列化整份文档。</summary>
        Task<string> GetIdentifierAsync();

        /// <summary>全部分组。系统参数这一行不存在时补上。</summary>
        Task<IReadOnlyList<ContentGroupRecord>> ListGroupsAsync();

        /// <summary>新建或改名。编码是键，已有编码只改名称和上级。</summary>
        Task SaveGroupAsync(string code, string name, string? parentCode);

        /// <summary>没有模型、没有子分组才能删。系统参数不能删。</summary>
        Task DeleteGroupAsync(string code);
    }
}

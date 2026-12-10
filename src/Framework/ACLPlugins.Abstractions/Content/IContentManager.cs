using ACLPlugins.Content.Handlers;

namespace ACLPlugins.Content
{
    /// <summary>内容项的生命周期入口。</summary>
    public interface IContentManager
    {
        /// <summary>按类型定义新建一个未保存的内容项（已焊好所有部件与字段，跑过 Activating/Initializing）。</summary>
        Task<ContentItem> NewAsync(string contentType);

        /// <summary>
        /// 按编码读取；读出时按最新定义补齐缺失部件（Loading）。
        /// 系统会话给了 orgId 必须同时给 enterpriseId（"*" 表示全部企业），否则抛 ArgumentException；同一编码多行时优先本组织、本企业的行。
        /// 组织隔离由仓储统一处理（<see cref="ACLPlugins.Data.IHasSharedOrg"/>），其他组织、其他企业的行读不到。
        /// </summary>
        Task<ContentItem?> GetAsync(string contentType, string code, string? orgId = null, string? enterpriseId = null);

        Task<ContentItem?> GetByIdAsync(long id);

        /// <summary>
        /// 某类型下当前会话可见的内容项（全局行 + 本组织行）。系统会话给定组织时必须同时给企业（"*" = 全部企业，否则抛 ArgumentException），再收窄到该值与全局行。
        /// </summary>
        Task<IReadOnlyList<ContentItem>> ListAsync(string contentType, string? orgId = null, string? enterpriseId = null);

        /// <summary>按页列出。只读这一页的行，不把整个模型载入内存。</summary>
        /// <param name="cancellationToken">调用方的取消（如 HttpContext.RequestAborted）：客户端断开时一并停掉库里的语句；它触发的取消不算语句超时。</param>
        Task<ContentItemPage> ListPageAsync(string contentType, ContentListQuery query, CancellationToken cancellationToken = default);

        Task<ContentValidateResult> ValidateAsync(ContentItem contentItem);

        /// <summary>依次执行校验、Creating、保存、Created；校验失败抛 <see cref="ContentValidationException"/>。</summary>
        Task CreateAsync(ContentItem contentItem);

        /// <summary>校验、Updating、按 ETag 乐观更新、Updated。</summary>
        Task UpdateAsync(ContentItem contentItem);

        Task RemoveAsync(ContentItem contentItem);

        /// <summary>在同一个内容事务中删除当前会话可写的多条记录，失败全部回滚。</summary>
        Task RemoveManyAsync(string contentType, IReadOnlyList<string> codes);
    }
}

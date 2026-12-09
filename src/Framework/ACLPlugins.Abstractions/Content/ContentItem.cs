using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ACLPlugins.Content
{
    /// <summary>
    /// 内容项：某个内容类型的一条实例。固定字段是表列，部件全部在 <see cref="ContentElement.Data"/> 里，键 = 部件挂接名。
    /// </summary>
    public class ContentItem : ContentElement
    {
        public ContentItem()
        {
            ContentItem = this;
        }

        public ContentItem(JsonObject data) : base(data)
        {
            ContentItem = this;
        }

        /// <summary>数据库主键（雪花 Id），新建时为 0。</summary>
        public long Id { get; set; }

        /// <summary>编码。同一类型、同一组织下唯一。</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>内容类型名。</summary>
        public string ContentType { get; set; } = string.Empty;

        /// <summary>名称。</summary>
        public string? Name { get; set; }

        /// <summary>企业，空表示全部企业共用。</summary>
        public string EnterpriseId { get; set; } = string.Empty;

        /// <summary>组织，空表示全局。</summary>
        public string OrgId { get; set; } = string.Empty;

        /// <summary>创建人。仓储插入时写入当前用户 Id。</summary>
        public string? CreatedBy { get; set; }

        public DateTime? CreatedAt { get; set; }

        /// <summary>修改人。</summary>
        public string? UpdatedBy { get; set; }

        public DateTime? UpdatedAt { get; set; }

        /// <summary>乐观并发标记，来自表行 ETag。新建时为空。</summary>
        public string? ETag { get; set; }

        /// <summary>是否已持久化。</summary>
        [JsonIgnore]
        public bool IsNew => Id == 0;
    }
}

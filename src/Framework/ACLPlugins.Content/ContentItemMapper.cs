using System.Text.Json;
using System.Text.Json.Nodes;
using ACL.SharedEntities;
using ACLPlugins.Content;

namespace ACLPlugins.Core.Content
{
    /// <summary>
    /// 内容项 ↔ 存储行 ↔ 传输 JSON。
    /// 存储：固定列 + Data(JSON)。传输：camelCase 固定键 + data 对象（部件 JSON 原样，键名不改）。
    /// </summary>
    public static class ContentItemMapper
    {
        public static ContentItem FromRecord(ContentItemRecord record)
        {
            ArgumentNullException.ThrowIfNull(record);
            var item = new ContentItem(ContentJson.Parse(record.DataJson))
            {
                Id = record.Id,
                Code = record.Code,
                ContentType = record.ContentType,
                Name = record.Name,
                EnterpriseId = record.EnterpriseId,
                OrgId = record.OrgId,
                CreatedBy = record.CreatedBy,
                CreatedAt = record.CreatedAt,
                UpdatedBy = record.UpdatedBy,
                UpdatedAt = record.UpdatedAt,
                ETag = record.ETag
            };
            return item;
        }

        /// <summary>把内容项写进行对象（新行或已读出的旧行）。调用前应 ApplyAll。</summary>
        public static void ToRecord(ContentItem item, ContentItemRecord record)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(record);

            record.ContentType = item.ContentType;
            record.Code = item.Code;
            record.OrgId = Global(item.OrgId);
            record.EnterpriseId = Global(item.EnterpriseId);
            record.Name = item.Name;
            record.DataJson = item.Data.ToJsonString();
        }

        /// <summary>空的组织/企业按全局 <c>*</c> 存，两列都不允许空。</summary>
        private static string Global(string? value)
            => string.IsNullOrWhiteSpace(value) ? ACLPlugins.Data.IHasOrg.Global : value.Trim();

        /// <summary>给 HTTP 返回用的形态。</summary>
        public static JsonObject ToTransport(ContentItem item)
        {
            item.ApplyAll();
            return new JsonObject
            {
                ["id"] = item.Id == 0 ? null : item.Id.ToString(),
                ["code"] = item.Code,
                ["contentType"] = item.ContentType,
                ["name"] = item.Name,
                ["enterpriseId"] = item.EnterpriseId,
                ["orgId"] = item.OrgId,
                ["createdBy"] = item.CreatedBy,
                ["createdAt"] = item.CreatedAt,
                ["updatedBy"] = item.UpdatedBy,
                ["updatedAt"] = item.UpdatedAt,
                ["etag"] = item.ETag,
                ["data"] = item.Data.DeepClone()
            };
        }

        /// <summary>把前端提交的 data 合并进内容项（未提交的键保留）。</summary>
        public static void MergeTransport(ContentItem item, JsonObject transport)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(transport);

            if (TryGetString(transport, "name", out var name)) item.Name = name;
            if (TryGetString(transport, "etag", out var etag) && !string.IsNullOrEmpty(etag)) item.ETag = etag;

            if (transport["data"] is JsonObject data)
            {
                // 已实例化的类型化视图会在 ApplyAll 时覆盖 JSON，先清掉让 JSON 成为唯一事实
                item.Elements.Clear();
                ContentJson.Merge(item.Data, data);
            }
        }

        private static bool TryGetString(JsonObject obj, string key, out string? value)
        {
            value = null;
            var node = obj[key] ?? obj[char.ToUpperInvariant(key[0]) + key[1..]];
            if (node == null) return false;
            if (node is JsonValue v && v.TryGetValue<string>(out var s))
            {
                value = s;
                return true;
            }

            value = node.ToJsonString().Trim('"');
            return true;
        }
    }
}

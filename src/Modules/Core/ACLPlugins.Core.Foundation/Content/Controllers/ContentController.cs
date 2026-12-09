using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Content;
using ACLPlugins.Content.Handlers;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content;
using ACLPlugins.Core.Content.Ui;
using ACLPlugins.Core.Security;
using ACLPlugins.Data;
using ACLPlugins.Security;
using Microsoft.Extensions.Logging;


namespace ACLPlugins.Core.Foundation.Content.Controllers
{
    /// <summary>
    /// 内容项读写。返回体 = 传输形态（id/code/name/.../data）+ form（按 UI 元数据扁平化的表单值）。
    /// 提交时 form 与 data 二选一，都给时先 data 后 form。
    /// </summary>
    [ApiRoute(BasePath = "/api/content", Name = "Content", Description = "内容项管理")]
    public class ContentController : ApiEndpoint
    {
        // 嵌入到其他页面时也读取模型数据自己的权限，避免继承父页面同名动作。
        [ApiFunction(Route = "/actions", Method = "GET", Description = "模型数据可用动作", Permission = PermissionCodes.ContentItemView)]
        public async Task<ApiResponse<IReadOnlyList<string>>> Actions()
        {
            var resource = new FoundationAppResources().GetResources().Single(r => r.Code == "ContentItems");
            var actions = await PageActionAccess.GrantedKeysAsync(
                GetService<ICurrentUserService>(), PermissionCodes.ModuleFoundation, resource);
            return Ok(actions);
        }

        private IContentManager Content => GetService<IContentManager>();

        private bool SessionHasNoOrganization()
        {
            var user = GetService<ICurrentUserService>();
            return user != null
                && !string.IsNullOrWhiteSpace(user.UserId)
                && string.IsNullOrWhiteSpace(user.OrgId);
        }
        private ContentUiMetaBuilder Meta => GetService<ContentUiMetaBuilder>();

        [ApiFunction(Route = "/ui", Method = "GET", Description = "内容类型的表单元数据", Permission = PermissionCodes.ContentItemView)]
        public async Task<ApiResponse<ContentUiMeta>> Ui(string contentType)
        {
            var meta = await Meta.BuildAsync(contentType);
            if (meta == null) return Fail<ContentUiMeta>($"内容类型 [{contentType}] 不存在", "NotFound");
            meta.Actions = new FoundationAppResources().GetResources().Single(r => r.Code == "ContentItems")
                .CustomActions.Select(action => new PageAction(action.Key, action.Label, action.Icon)).ToList();
            return Ok(meta);
        }

        [ApiFunction(Route = "/types", Method = "GET", Description = "可列表的内容类型（供内容项菜单/首页）", Permission = PermissionCodes.ContentItemView)]
        public async Task<ApiResponse<List<JsonObject>>> ListableTypes()
        {
            var definitions = GetService<IContentDefinitionManager>();
            var types = await definitions.ListTypeDefinitionsAsync();
            var list = types
                .Select(t => (Type: t, Settings: t.GetSettings<ACLPlugins.Content.Settings.ContentTypeSettings>()))
                .Where(x => x.Settings.Listable)
                .OrderBy(x => x.Type.DisplayName, StringComparer.CurrentCulture)
                .Select(x => new JsonObject
                {
                    ["name"] = x.Type.Name,
                    ["displayName"] = x.Type.DisplayName,
                    ["creatable"] = x.Settings.Creatable,
                    ["category"] = x.Settings.Category,
                    ["description"] = x.Settings.Description
                })
                .ToList();
            return Ok(list);
        }

        [ApiFunction(Route = "/items", Method = "GET", Description = "分页列出内容项", Permission = PermissionCodes.ContentItemView)]
        public async Task<ApiResponse<PagedResult<JsonObject>>> List(
            string contentType,
            int skip = 0,
            int take = 25,
            string? code = null,
            string? sort = null,
            bool desc = false,
            string? filterField = null,
            string? filterValue = null,
            string? filters = null)
        {
            Logger.LogInformation("[ContentController.List] Request for {ContentType}. HttpUser: {HttpUser}, IsAuth: {IsAuth}",
                contentType, HttpContext?.User?.Identity?.Name, HttpContext?.User?.Identity?.IsAuthenticated);
            var meta = await Meta.BuildAsync(contentType);
            if (meta == null) return Fail<PagedResult<JsonObject>>($"内容类型 [{contentType}] 不存在", "NotFound");

            RejectClientScope(QueryHasScope());

            var query = new ContentListQuery
            {
                Skip = skip,
                Take = take,
                Code = code,
                Sort = sort,
                Descending = desc,
                FilterField = filterField,
                FilterValue = filterValue,
                Filters = ParseFilters(filters)
            };
            var size = query.NormalizedTake;
            // 没有组织的会话不读组织里的行。按空表返回，页面就显示「暂无数据」。
            if (!DataAuthContext.IsLoadAll && SessionHasNoOrganization())
                return Ok(new PagedResult<JsonObject>(0, [], query.NormalizedSkip / size + 1, size));
            ContentItemPage page;
            page = await Content.ListPageAsync(contentType, query, HttpContext?.RequestAborted ?? default);
            var definition = await GetService<IContentDefinitionManager>().GetTypeDefinitionAsync(contentType);
            return Ok(new PagedResult<JsonObject>(page.Total, page.Items.Select(item => ToPageItem(item, meta, definition)).ToList(),
                query.NormalizedSkip / size + 1, size) { TotalCapped = page.TotalCapped });
        }

        [ApiFunction(Route = "/items/detail", Method = "GET", Description = "读取内容项", Permission = PermissionCodes.ContentItemView)]
        public async Task<ApiResponse<JsonObject>> Get(string contentType, string itemKey)
        {
            RejectClientScope(QueryHasScope());
            var meta = await Meta.BuildAsync(contentType);
            if (meta == null) return Fail<JsonObject>($"内容类型 [{contentType}] 不存在", "NotFound");

            var item = await Content.GetAsync(contentType, itemKey);
            return item == null ? Fail<JsonObject>($"内容项 [{contentType}/{itemKey}] 不存在", "NotFound") : Ok(ToResponse(item, meta));
        }

        [ApiFunction(Route = "/items", Method = "POST", Description = "新建内容项", Permission = PermissionCodes.ContentItemAdd)]
        public async Task<ApiResponse<JsonObject>> Create(JsonObject body, string? contentType = null)
        {
            body ??= new JsonObject();
            contentType = !string.IsNullOrWhiteSpace(contentType) ? contentType : ReadString(body, "contentType");
            if (string.IsNullOrWhiteSpace(contentType)) return Fail<JsonObject>("缺少 contentType 参数", "InvalidRequest");

            var meta = await Meta.BuildAsync(contentType);
            if (meta == null) return Fail<JsonObject>($"内容类型 [{contentType}] 不存在", "NotFound");
            if (!meta.Creatable) return Fail<JsonObject>($"内容类型 [{meta.DisplayName}] 不允许手工新建", "NotCreatable");

            RejectClientScope(QueryHasScope() || BodyHasScope(body));
            var item = await Content.NewAsync(contentType);
            // 编码只认请求。没写就留空，由「编码不能为空」拒绝，不另造一串编码。
            var requestedKey = ReadString(body, "code");
            item.Code = string.IsNullOrWhiteSpace(requestedKey) ? string.Empty : requestedKey.Trim();
            ApplyBody(item, meta, body);
            // 组织/企业由会话决定（内容管理器按 OrgScope 落），请求体里的 orgId/enterpriseId 不认。
            // 查重只拦「本组织已有同编码」；全局 * 同编码仍允许本组织再建一条覆盖（库唯一键含 OrgId）。
            var existing = await Content.GetAsync(contentType, item.Code);
            if (existing != null
                && string.Equals(existing.OrgId, item.OrgId, StringComparison.Ordinal)
                && string.Equals(existing.EnterpriseId, item.EnterpriseId, StringComparison.Ordinal))
                return Fail<JsonObject>("编码已存在", "Duplicate");

            try
            {
                await Content.CreateAsync(item);
            }
            catch (ContentValidationException ex)
            {
                return ValidationFailed(ex);
            }

            return Ok(ToResponse(item, meta));
        }

        [ApiFunction(Route = "/items", Method = "PUT", Description = "修改内容项", Permission = PermissionCodes.ContentItemSave)]
        public async Task<ApiResponse<JsonObject>> Update(JsonObject body, string? contentType = null, string? itemKey = null)
        {
            body ??= new JsonObject();
            contentType = !string.IsNullOrWhiteSpace(contentType) ? contentType : ReadString(body, "contentType");
            itemKey = !string.IsNullOrWhiteSpace(itemKey) ? itemKey : (ReadString(body, "itemKey") ?? ReadString(body, "code"));
            if (string.IsNullOrWhiteSpace(contentType) || string.IsNullOrWhiteSpace(itemKey))
                return Fail<JsonObject>("缺少 contentType 或 itemKey 参数", "InvalidRequest");

            var meta = await Meta.BuildAsync(contentType);
            if (meta == null) return Fail<JsonObject>($"内容类型 [{contentType}] 不存在", "NotFound");

            RejectClientScope(QueryHasScope() || BodyHasScope(body));
            var item = await Content.GetAsync(contentType, itemKey);
            if (item == null) return Fail<JsonObject>($"内容项 [{contentType}/{itemKey}] 不存在", "NotFound");

            // 并发条件只认客户端读到的 ETag；不带就拒绝，不拿库里刚读出来的顶上
            var etag = ReadNodeString(body["etag"] ?? body["ETag"]);
            if (string.IsNullOrWhiteSpace(etag))
                return Fail<JsonObject>("保存必须带上读取时的 ETag，请刷新后重试。", "Concurrency");
            ApplyBody(item, meta, body);
            item.ETag = etag;

            try
            {
                await Content.UpdateAsync(item);
            }
            catch (ContentValidationException ex)
            {
                return ValidationFailed(ex);
            }

            return Ok(ToResponse(item, meta));
        }

        [ApiFunction(Route = "/items", Method = "DELETE", Description = "删除内容项", Permission = PermissionCodes.ContentItemDelete)]
        public async Task<ApiResponse> Delete(string contentType, string itemKey)
        {
            RejectClientScope(QueryHasScope());
            var item = await Content.GetAsync(contentType, itemKey);
            if (item == null) return Fail($"内容项 [{contentType}/{itemKey}] 不存在", "NotFound");

            await Content.RemoveAsync(item);
            return Ok();
        }

        [ApiFunction(Route = "/items/delete-batch", Method = "POST", Description = "批量删除内容项", Permission = PermissionCodes.ContentItemDelete)]
        public async Task<ApiResponse> DeleteBatch(JsonObject body, string contentType)
        {
            RejectClientScope(QueryHasScope() || BodyHasScope(body));
            if (body["keys"] is not JsonArray keys || keys.Count == 0)
                throw new InvalidRequestException("请选择要删除的数据。");
            var names = keys.Select(key => key?.GetValue<string>()).ToArray();
            if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
                throw new InvalidRequestException("删除编码不能为空或重复。");
            await Content.RemoveManyAsync(contentType, names.Select(name => name!).ToArray());
            return Ok();
        }

        private static void ApplyBody(ContentItem item, ContentUiMeta meta, JsonObject body)
        {
            ContentItemMapper.MergeTransport(item, body);
            if (body["form"] is JsonObject form)
            {
                ContentFormMapper.ApplyForm(item, meta, form);
            }

            // 请求没带名称时，名称跟编码。带了空名称就留空，必填交给字段校验。
            if (string.IsNullOrWhiteSpace(item.Name) && !RequestIncludedName(body, meta))
            {
                item.Name = item.Code;
            }
        }

        private static bool RequestIncludedName(JsonObject body, ContentUiMeta meta)
        {
            if (body.ContainsKey("name") || body.ContainsKey("Name")) return true;
            if (body["form"] is not JsonObject form) return false;
            foreach (var prop in meta.UiConfig.DetailProperties)
            {
                if (!ContentBuiltinFields.IsName(meta.ContentType, prop.PropertyName)) continue;
                if (form.ContainsKey(prop.PropertyName)) return true;
                var camel = char.ToLowerInvariant(prop.PropertyName[0]) + prop.PropertyName[1..];
                if (form.ContainsKey(camel)) return true;
            }
            return false;
        }

        private static JsonObject ToResponse(ContentItem item, ContentUiMeta meta)
        {
            var transport = ContentItemMapper.ToTransport(item);
            transport["form"] = ContentFormMapper.ToForm(item, meta);
            return transport;
        }

        private static JsonObject ToPageItem(ContentItem item, ContentUiMeta meta, ACLPlugins.Content.Metadata.ContentTypeDefinition? definition)
        {
            var flat = item.Data.DeepClone();
            ContentValueLayout.Expand(item, definition);
            var transport = ToResponse(item, meta);
            transport["data"] = flat;
            return transport;
        }

        private static ApiResponse<JsonObject> ValidationFailed(ContentValidationException ex)
            => ContentValidationResponse.Failed(ex.Result);

        private static IReadOnlyList<ContentColumnFilter>? ParseFilters(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            JsonNode? node;
            try { node = JsonNode.Parse(raw); }
            catch (System.Text.Json.JsonException) { return null; }
            if (node is not JsonArray array) return null;
            var list = new List<ContentColumnFilter>();
            foreach (var entry in array)
            {
                if (entry is not JsonObject obj) continue;
                var field = ReadNodeString(obj["field"] ?? obj["Field"]);
                if (string.IsNullOrWhiteSpace(field)) continue;
                var values = new List<string>();
                if ((obj["values"] ?? obj["Values"]) is JsonArray vals)
                {
                    foreach (var val in vals)
                    {
                        // 空串保留：F == '' 是“字段值为空”的筛选（Q11），不是“没筛选”；null 才丢
                        var text = val == null ? null : ReadNodeString(val);
                        if (text != null) values.Add(text);
                    }
                }
                if (values.Count > 0)
                    list.Add(new ContentColumnFilter { Field = field, Values = values });
            }
            return list.Count == 0 ? null : list;
        }

        private static string? ReadString(JsonObject body, string key) => ReadNodeString(body[key]);

        private static string? ReadNodeString(JsonNode? node)
        {
            if (node is JsonValue v && v.TryGetValue<string>(out var s)) return s;
            return node?.ToJsonString().Trim('"');
        }

        /// <summary>组织/企业只来自会话：原始请求里带了就拒绝（PRBOT 第 1 项）。</summary>
        private bool QueryHasScope() => HttpContext?.Request.Query.Keys.Any(IsScopeKey) == true;

        private static bool BodyHasScope(JsonObject body) => body.Any(p => IsScopeKey(p.Key));

        private static bool IsScopeKey(string key)
            => string.Equals(key, "orgId", StringComparison.OrdinalIgnoreCase) || string.Equals(key, "enterpriseId", StringComparison.OrdinalIgnoreCase);

        private static void RejectClientScope(bool present)
        {
            if (present)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("组织/企业由会话决定，请求里不能指定。");
        }
    }
}

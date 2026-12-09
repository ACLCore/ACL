using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using SqlSugar;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Data;
using ACL.SharedEntities;

namespace ACLPlugins.Runtime.Endpoints
{
    /// <summary>
    /// 用户表格列个性化配置端点，仅允许读写当前登录用户（<see cref="ApiEndpoint.UserId"/>）的配置。
    /// 未登录请求或调用方在查询串/请求体中显式传入 userId 时一律拒绝。
    /// </summary>
    [ApiRoute(BasePath = "/api/table-config", Name = "TableConfig", Description = "用户表格列个性化配置端点")]
    public class TableConfigEndpoint : ApiEndpoint
    {
        internal const string UserIdNotAllowedMessage =
            "表格配置只能读写当前登录用户自己的，不支持 userId 参数；别人的配置不在你的数据范围内。";

        private ISqlSugarClient Db => GetService<ISqlSugarClient>();

        /// <summary>
        /// 获取当前用户的表格配置
        /// </summary>
        [ApiFunction(Route = "/get/{tableId}", Method = "GET", Description = "获取当前用户的表格配置", CheckPermission = false)]
        public async Task<ApiResponse<object>> GetConfig(string tableId)
        {
            if (string.IsNullOrWhiteSpace(tableId))
                return Fail<object>("tableId is required.", KnownErrorCodes.InvalidArgument);
            if (CallerNamesUser())
                return Fail<object>(UserIdNotAllowedMessage, KnownErrorCodes.Forbidden);

            var currentUserId = UserId;
            if (!IsAuthenticated || string.IsNullOrWhiteSpace(currentUserId))
                return Fail<object>("未登录", KnownErrorCodes.Unauthenticated);

            var record = await Db.Queryable<SysUserTableConfig>()
                .Where(c => c.TableId == tableId && c.UserId == currentUserId && !c.IsDeleted)
                .FirstAsync();

            var configJson = (record == null || string.IsNullOrWhiteSpace(record.ConfigJson)) ? "{}" : record.ConfigJson;
            return Ok<object>(new { tableId, configJson });
        }

        /// <summary>
        /// 保存当前用户的表格配置
        /// </summary>
        [ApiFunction(Route = "/save", Method = "POST", Description = "保存当前用户的表格配置", CheckPermission = false)]
        public async Task<ApiResponse<object>> SaveConfig(TableConfigDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.TableId))
                return Fail<object>("TableId is required.", KnownErrorCodes.InvalidArgument);
            if (CallerNamesUser(dto))
                return Fail<object>(UserIdNotAllowedMessage, KnownErrorCodes.Forbidden);

            var userId = UserId;
            if (!IsAuthenticated || string.IsNullOrWhiteSpace(userId))
                return Fail<object>("未登录", KnownErrorCodes.Unauthenticated);
            var json = dto.ConfigJson ?? "{}";

            var repo = GetService<IRepository<SysUserTableConfig>>();
            var record = await repo.GetListAsync(c => c.TableId == dto.TableId && c.UserId == userId);
            var existing = record.Count > 0 ? record[0] : null;

            if (existing == null)
            {
                await repo.InsertAsync(new SysUserTableConfig
                {
                    UserId = userId,
                    TableId = dto.TableId,
                    ConfigJson = json,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = userId
                });
            }
            else
            {
                existing.ConfigJson = json;
                existing.UpdatedAt = DateTime.UtcNow;
                existing.UpdatedBy = userId;
                await repo.UpdateAsync(existing);
            }

            return Ok<object>(new { tableId = dto.TableId });
        }

        /// <summary>
        /// 重置当前用户的表格配置
        /// </summary>
        [ApiFunction(Route = "/reset/{tableId}", Method = "POST", Description = "重置当前用户的表格配置", CheckPermission = false)]
        public async Task<ApiResponse> ResetConfig(string tableId)
        {
            if (string.IsNullOrWhiteSpace(tableId))
                return Fail("tableId is required.", KnownErrorCodes.InvalidArgument);
            if (CallerNamesUser())
                return Fail(UserIdNotAllowedMessage, KnownErrorCodes.Forbidden);

            var currentUserId = UserId;
            if (!IsAuthenticated || string.IsNullOrWhiteSpace(currentUserId))
                return Fail("未登录", KnownErrorCodes.Unauthenticated);

            await GetService<IRepository<SysUserTableConfig>>()
                .DeleteAsync(c => c.TableId == tableId && c.UserId == currentUserId);

            return Ok();
        }

        /// <summary>请求在查询串或请求体里带了 userId（大小写不敏感）。</summary>
        private bool CallerNamesUser(TableConfigDto? dto = null)
        {
            var query = HttpContext?.Request?.Query;
            if (query != null && query.Keys.Any(IsUserIdKey))
                return true;
            return dto?.Extra != null && dto.Extra.Keys.Any(IsUserIdKey);
        }

        private static bool IsUserIdKey(string key) => string.Equals(key, "userId", StringComparison.OrdinalIgnoreCase);
    }

    public class TableConfigDto
    {
        public string TableId { get; set; } = string.Empty;
        public string ConfigJson { get; set; } = "{}";

        /// <summary>未识别的字段。用来发现调用方仍在传已停用的 userId，发现就拒绝，而不是悄悄忽略。</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }
}

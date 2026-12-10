using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Operations.DTOs;
using ACL.SharedEntities;
using ACLPlugins.Data.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Runtime.Endpoints
{
    /// <summary>
    /// 统一数据操作接入端点。所有注册实体的增删改查都通过此入口：
    /// <c>list</c>（分页查询，GET/POST 均支持）、<c>save</c>（保存）、<c>execute</c>（批量操作）。
    /// 内置动态 RBAC 权限校验（基于 ICurrentUserService）。
    /// </summary>
    [ApiRoute(BasePath = "/api/data", Name = "DataOperations", Description = "统一数据操作接入端点")]
    public class DataEndpoint : ApiEndpoint
    {
        private DataOperations? _data;
        private DataOperations Data => _data ??= new DataOperations(ServiceProvider);

        private ICurrentUserService? CurrentUser => ServiceProvider?.GetService<ICurrentUserService>();

        private int DefaultPageSize => ServiceProvider?.GetService<IConfiguration>()?.GetValue<int>("Pagination:DefaultPageSize", 50) ?? 50;

        private EntityReadAccessPolicy ReadAccess => EntityReadAccessPolicy.For(Data, CheckPermissionAsync);

        /// <summary>Read one declared aggregate selection through its authorized owner page.</summary>
        [ApiFunction(Route = "/{entity}/{id}/fields/{field}", Method = "GET", Description = "读取集合选择字段", CheckPermission = false)]
        public async Task<ApiResponse<SelectionFieldSnapshot>> SelectionField(string entity,string id,string field,string? viewCode=null)
        {
            var page=ACLPlugins.UI.Definition.ClientMetaModel.PageViewLocator.GetMeta(viewCode ?? entity)
                ?? throw new NotFoundException("页面不存在。");
            var permission=string.IsNullOrWhiteSpace(page.ModuleKey) || page.IsPart
                ? EntityPermission.For(entity,"View")
                : PermissionCodes.ForAction(page.ModuleKey,page.ViewCode,"View");
            if(!await CheckPermissionAsync(permission))throw ForbiddenException.NoPermission(permission,entity);
            return Ok(await Data.ReadSelectionAsync(entity,id,field,viewCode));
        }

        /// <summary>
        /// 分页查询 (GET)。
        /// </summary>
        [ApiFunction(Route = "/{entity}/list", Method = "GET", Description = "分页查询实体列表", CheckPermission = false)]
        public Task<ApiResponse<PagedResult<object>>> ListGet(
            string entity,
            string? filter = null,
            string? orderBy = null,
            int? pageIndex = null,
            int? pageSize = null,
            string? includes = null,
            string? viewCode = null)
            => ExecuteListAsync(entity, filter, orderBy, pageIndex ?? 1, pageSize ?? DefaultPageSize, ParseIncludes(includes), viewCode);

        /// <summary>
        /// 分页查询 (POST)。
        /// </summary>
        [ApiFunction(Route = "/{entity}/list", Method = "POST", Description = "分页查询实体列表", CheckPermission = false)]
        public Task<ApiResponse<PagedResult<object>>> ListPost(
            string entity,
            JsonElement payload = default,
            string? includes = null,
            string? viewCode = null)
        {
            string? filter = null;
            string? orderBy = null;
            int pageIndex = 1;
            int pageSize = DefaultPageSize;
            var includeList = ParseIncludes(includes);

            if (payload.ValueKind == JsonValueKind.Object)
            {
                if (TryGetPropertyIgnoreCase(payload, "Filter", out var fp) && fp.ValueKind == JsonValueKind.String)
                    filter = fp.GetString();
                if (TryGetPropertyIgnoreCase(payload, "OrderBy", out var op) && op.ValueKind == JsonValueKind.String)
                    orderBy = op.GetString();
                if (TryGetPropertyIgnoreCase(payload, "PageIndex", out var pip) && pip.ValueKind == JsonValueKind.Number)
                    pageIndex = pip.GetInt32();
                if (TryGetPropertyIgnoreCase(payload, "PageSize", out var psp) && psp.ValueKind == JsonValueKind.Number)
                    pageSize = psp.GetInt32();
                if (TryGetPropertyIgnoreCase(payload, "Includes", out var incProp))
                {
                    if (incProp.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var elem in incProp.EnumerateArray())
                            if (elem.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(elem.GetString()))
                                includeList.Add(elem.GetString()!.Trim());
                    }
                    else if (incProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(incProp.GetString()))
                    {
                        includeList.AddRange(ParseIncludes(incProp.GetString()));
                    }
                }
            }

            return ExecuteListAsync(entity, filter, orderBy, pageIndex, pageSize, includeList, viewCode);
        }

        private async Task<ApiResponse<PagedResult<object>>> ExecuteListAsync(
            string entity,
            string? filter,
            string? orderBy,
            int pageIndex,
            int pageSize,
            List<string> includeList,
            string? viewCode)
        {
            if (!EntityRegistry.ContainsEntity(entity))
                return Fail<PagedResult<object>>($"Entity {entity} is not registered.", KnownErrorCodes.NotFound);

            if (!await CheckPermissionAsync(EntityPermission.For(entity, "View")))
                throw ForbiddenException.NoPermission(EntityPermission.For(entity, "View"), entity);

            var access = await ReadAccess.ResolveAsync(entity, includeList, viewCode);
            var result = await Data.GetAllPagedAsync(
                entity,
                filter,
                orderBy,
                pageIndex,
                pageSize,
                includeList,
                viewCode: viewCode,
                skipEagerLoad: access.SkipEagerLoad,
                deniedChildEntities: access.DeniedChildEntities);
            return Ok(result);
        }

        /// <summary>
        /// 保存单条记录（自动识别新增/修改/删除），支持连带 1:N 子表一起保存。
        /// </summary>
        [ApiFunction(Route = "/{entity}/save", Method = "POST", Description = "保存单条或主从记录", CheckPermission = false)]
        public async Task<ApiResponse<object>> Save(string entity, JsonElement payload, string? action = null, string? viewCode = null)
        {
            if (!EntityRegistry.ContainsEntity(entity))
                return Fail<object>($"Entity {entity} is not registered.", KnownErrorCodes.NotFound);

            DataAction? forcedAction = null;
            if (!string.IsNullOrWhiteSpace(action))
            {
                if (Enum.TryParse<DataAction>(action, true, out var parsed))
                    forcedAction = parsed;
                else
                    return Fail<object>($"Unsupported action '{action}'.", KnownErrorCodes.InvalidAction);
            }

            // 动态识别操作类型并进行 RBAC 鉴权
            var requiredPerm = EntityPermission.ForSave(entity, Data.ResolveSaveAction(entity, payload, forcedAction, viewCode));
            if (!await CheckPermissionAsync(requiredPerm))
                throw ForbiddenException.NoPermission(requiredPerm, entity);

            return await ExecuteWithValidationAsync(() => Data.SaveAsync(entity, payload, forcedAction, viewCode));
        }

        /// <summary>
        /// 批量执行保存或更新
        /// </summary>
        [ApiFunction(Route = "/{entity}/execute", Method = "POST", Description = "批量执行保存与操作", CheckPermission = false)]
        public async Task<ApiResponse<object>> Execute(string entity, JsonElement payload, string? viewCode = null)
        {
            if (!EntityRegistry.ContainsEntity(entity))
                return Fail<object>($"Entity {entity} is not registered.", KnownErrorCodes.NotFound);

            if (payload.ValueKind == JsonValueKind.Object && string.IsNullOrWhiteSpace(viewCode)
                && TryGetPropertyIgnoreCase(payload, "viewCode", out var vc) && vc.ValueKind == JsonValueKind.String)
            {
                viewCode = vc.GetString();
            }

            foreach (var action in Data.ResolveBatchSaveActions(entity, payload, viewCode).Select(EntityPermission.ActionName).Distinct())
            {
                var code = EntityPermission.For(entity, action);
                if (!await CheckPermissionAsync(code))
                    throw ForbiddenException.NoPermission(code, entity);
            }

            return await ExecuteWithValidationAsync(async () =>
                (object)new { success = await Data.BatchSavePayloadAsync(entity, payload, viewCode) });
        }

        private async Task<ApiResponse<object>> ExecuteWithValidationAsync(Func<Task<object>> work)
        {
            try
            {
                return Ok(await work());
            }
            catch (Exception ex)
            {
                var validation = FindValidationException(ex);
                if (validation != null)
                    return Fail<object>(validation.Message, KnownErrorCodes.ValidationFailed, validation);
                throw;
            }
        }

        /// <summary>
        /// 导出 Excel 数据
        /// </summary>
        [ApiFunction(Route = "/{entity}/export", Method = "POST", Description = "导出 Excel 数据", CheckPermission = false)]
        public async Task<ApiResponse<object>> Export(string entity, JsonElement payload = default, string? viewCode = null)
        {
            if (!EntityRegistry.ContainsEntity(entity))
                return Fail<object>($"Entity {entity} is not registered.", KnownErrorCodes.NotFound);

            if (!await CheckPermissionAsync(EntityPermission.For(entity, "Export")) &&
                !await CheckPermissionAsync(EntityPermission.For(entity, "View")))
            {
                throw ForbiddenException.NoPermission(EntityPermission.For(entity, "Export"), entity);
            }

            ExportRequestDto dto;
            try
            {
                dto = payload.ValueKind == JsonValueKind.Object
                    ? JsonSerializer.Deserialize<ExportRequestDto>(payload.GetRawText(), DataOperations.JsonOptions) ?? new ExportRequestDto()
                    : new ExportRequestDto();
            }
            catch (JsonException ex)
            {
                // 参数格式错（如 Includes 传成字符串）：返回 400，异常细节只进日志，不回给客户端
                LogWarning("导出参数格式错误 [{Entity}]: {Error}", entity, ex.Message);
                return Fail<object>("导出参数格式错误：Includes 必须是字符串数组。", KnownErrorCodes.InvalidArgument);
            }

            // 导出会连带加载子表/关联实体（客户端 includes + 视图自动带出的），每个都要有查看权限。
            var access = await ReadAccess.ResolveAsync(entity, dto.Includes, viewCode);

            if (HttpContext == null)
                return Fail<object>("HttpContext 不可用", KnownErrorCodes.InternalServerError);

            try
            {
                await using var stream = await Data.ExportToExcelAsync(
                    entity, dto, viewCode, access.SkipEagerLoad, access.DeniedChildEntities, HttpContext.RequestAborted);
                return await WriteExcelStreamAsync(stream, ExcelDownloadNames.ContentDisposition(entity, ExcelDownloadNames.Export), includeLength: true, HttpContext.RequestAborted);
            }
            catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested)
            {
                return Ok<object>(new { success = false });
            }
            catch (Exception ex)
            {
                LogError(ex, "导出失败 [{Entity}]", entity);
                return Fail<object>("导出失败，请联系管理员查看服务端日志。", KnownErrorCodes.InternalServerError);
            }
        }

        /// <summary>
        /// 下载 Excel 导入空白模板
        /// </summary>
        [ApiFunction(Route = "/{entity}/import-template", Method = "GET", Description = "下载 Excel 导入模板", CheckPermission = false)]
        public async Task<ApiResponse<object>> DownloadImportTemplate(string entity, string? viewCode = null)
        {
            if (!EntityRegistry.ContainsEntity(entity))
                return Fail<object>($"Entity {entity} is not registered.", KnownErrorCodes.NotFound);

            if (!await HasImportPermissionAsync(entity))
                throw ForbiddenException.NoPermission(EntityPermission.For(entity, "Import"), entity);

            if (HttpContext == null)
                return Fail<object>("HttpContext 不可用", KnownErrorCodes.InternalServerError);

            await using var stream = await Data.GenerateImportTemplateAsync(entity, viewCode);
            return await WriteExcelStreamAsync(stream, ExcelDownloadNames.ContentDisposition(entity, ExcelDownloadNames.ImportTemplate));
        }

        /// <summary>
        /// 预校验 Excel 导入数据（生成各行预览，不写入数据库）
        /// </summary>
        [ApiFunction(Route = "/{entity}/import-preview", Method = "POST", Description = "预校验 Excel 导入数据", CheckPermission = false)]
        public async Task<ApiResponse<ImportPreviewDto>> ImportPreview(string entity, string? viewCode = null)
        {
            if (!EntityRegistry.ContainsEntity(entity))
                return Fail<ImportPreviewDto>($"Entity {entity} is not registered.", KnownErrorCodes.NotFound);

            if (!await HasImportPermissionAsync(entity))
            {
                throw ForbiddenException.NoPermission(EntityPermission.For(entity, "Import"), entity);
            }

            Stream? stream = null;
            if (HttpContext?.Request.HasFormContentType == true && HttpContext.Request.Form.Files.Count > 0)
            {
                var file = HttpContext.Request.Form.Files[0];
                stream = file.OpenReadStream();
            }

            if (stream == null)
            {
                return Fail<ImportPreviewDto>("未检测到上传的 Excel 文件", KnownErrorCodes.InvalidArgument);
            }

            using (stream)
            {
                var preview = await Data.PreviewImportFromExcelAsync(entity, stream, viewCode);
                return Ok(preview);
            }
        }

        /// <summary>
        /// 导入 Excel 数据
        /// </summary>
        [ApiFunction(Route = "/{entity}/import", Method = "POST", Description = "导入 Excel 数据", CheckPermission = false)]
        public async Task<ApiResponse<ImportResultDto>> Import(string entity, string? viewCode = null)
        {
            if (!EntityRegistry.ContainsEntity(entity))
                return Fail<ImportResultDto>($"Entity {entity} is not registered.", KnownErrorCodes.NotFound);

            if (!await HasImportPermissionAsync(entity))
            {
                throw ForbiddenException.NoPermission(EntityPermission.For(entity, "Import"), entity);
            }

            Stream? stream = null;
            IReadOnlySet<int>? validRowIndexes = null;
            if (HttpContext?.Request.HasFormContentType == true && HttpContext.Request.Form.Files.Count > 0)
            {
                var form = HttpContext.Request.Form;
                var file = form.Files[0];
                stream = file.OpenReadStream();

                if (form.TryGetValue("validRowIndexes", out var indexesJson) && !string.IsNullOrWhiteSpace(indexesJson))
                {
                    var indexes = JsonSerializer.Deserialize<List<int>>(indexesJson!, DataOperations.JsonOptions);
                    if (indexes != null && indexes.Count > 0)
                        validRowIndexes = indexes.ToHashSet();
                }
            }

            if (stream == null)
            {
                return Fail<ImportResultDto>("未检测到上传的 Excel 文件", KnownErrorCodes.InvalidArgument);
            }

            using (stream)
            {
                var result = await Data.ImportFromExcelAsync(entity, stream, validRowIndexes, viewCode);
                return Ok(result);
            }
        }

        /// <summary>
        /// 导出导入失败数据
        /// </summary>
        [ApiFunction(Route = "/{entity}/export-failed", Method = "POST", Description = "导出导入失败数据", CheckPermission = false)]
        public async Task<ApiResponse<object>> ExportFailed(string entity, JsonElement payload = default)
        {
            if (!EntityRegistry.ContainsEntity(entity))
                return Fail<object>($"Entity {entity} is not registered.", KnownErrorCodes.NotFound);

            if (!await HasImportPermissionAsync(entity))
            {
                throw ForbiddenException.NoPermission(EntityPermission.For(entity, "Import"), entity);
            }

            ExportFailedRequestDto? req;
            try
            {
                req = payload.ValueKind == JsonValueKind.Object
                    ? JsonSerializer.Deserialize<ExportFailedRequestDto>(payload.GetRawText(), DataOperations.JsonOptions)
                    : null;
            }
            catch (JsonException ex)
            {
                LogWarning("导出失败数据参数格式错误 [{Entity}]: {Error}", entity, ex.Message);
                return Fail<object>("导出参数格式错误。", KnownErrorCodes.InvalidArgument);
            }

            if (req?.FailedRows == null || req.FailedRows.Count == 0)
                return Fail<object>("没有失败数据可供导出", KnownErrorCodes.InvalidArgument);

            if (HttpContext == null)
                return Fail<object>("HttpContext 不可用", KnownErrorCodes.InternalServerError);

            await using var stream = await Data.ExportFailedRowsAsync(req.FailedRows);
            return await WriteExcelStreamAsync(stream, ExcelDownloadNames.ContentDisposition(entity, ExcelDownloadNames.ImportFailed));
        }

        private async Task<ApiResponse<object>> WriteExcelStreamAsync(Stream stream, string contentDisposition, bool includeLength = false, CancellationToken ct = default)
        {
            HttpContext!.Response.ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            HttpContext.Response.Headers["Content-Disposition"] = contentDisposition;
            if (includeLength) HttpContext.Response.ContentLength = stream.Length;
            await stream.CopyToAsync(HttpContext.Response.Body, ct);
            return Ok<object>(new { success = true });
        }

        private async Task<bool> HasImportPermissionAsync(string entity)
            => await CheckPermissionAsync(EntityPermission.For(entity, "Import"))
            || await CheckPermissionAsync(EntityPermission.For(entity, "Add"));

        private async Task<bool> CheckPermissionAsync(string permissionCode)
        {
            if (CurrentUser == null) return false;
            return await CurrentUser.HasPermissionAsync(permissionCode);
        }

        private static EntityValidationException? FindValidationException(Exception ex)
        {
            for (var current = ex; current != null; current = current.InnerException)
            {
                if (current is EntityValidationException validation) return validation;
            }
            return null;
        }

        private static List<string> ParseIncludes(string? includes)
        {
            var list = new List<string>();
            if (!string.IsNullOrEmpty(includes))
                list.AddRange(includes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return list;
        }

        /// <summary>读取 JSON 对象的键，忽略大小写（精确匹配优先）。</summary>
        private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
        {
            if (obj.TryGetProperty(name, out value)) return true;
            foreach (var p in obj.EnumerateObject())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = p.Value;
                    return true;
                }
            }
            value = default;
            return false;
        }
    }
}

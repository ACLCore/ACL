using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Attachments;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Foundation.FileStorage;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Core.Foundation.Attachments
{
    [ApiRoute(BasePath = "/api/attachments", Name = "Attachments", Description = "通用实体附件")]
    public class AttachmentEndpoint : ApiEndpoint
    {
        private IRepository<SysAttachment> Repo => GetService<IRepository<SysAttachment>>();
        private IFileStore? FallbackStore => ServiceProvider.GetService(typeof(IFileStore)) as IFileStore;
        private IFileStoreRegistry? Registry => ServiceProvider.GetService(typeof(IFileStoreRegistry)) as IFileStoreRegistry;
        private IFileStorageSettings StorageSettings => GetService<IFileStorageSettings>();

        [ApiFunction(Route = "/{ownerType}/{ownerId}", Method = "GET", Description = "列出宿主附件", CheckPermission = false)]
        public async Task<ApiResponse<object>> List(string ownerType, string ownerId)
        {
            if (!AttachmentOwner.TryNormalize(ownerType, ownerId, out var type, out var id, out var error))
                return Fail<object>(error, "INVALID_OWNER");
            if (!AttachmentAccess.TryQualifyOwner(type, out type, out error))
                return Fail<object>(error, "INVALID_OWNER");
            var denied = await AttachmentAccess.CheckAsync(ServiceProvider, type, id, AttachmentAction.View);
            if (denied != null)
                return Fail<object>(denied, KnownErrorCodes.Forbidden);

            IReadOnlyList<SysAttachment> rows;
            using (DataAuthContext.LoadAll("宿主单据查看权限已校验，按宿主查询附件列表"))
                rows = await Repo.GetListAsync(x => x.OwnerType == type && x.OwnerId == id);

            var currentUser = ServiceProvider.GetService<ICurrentUserService>();
            var isUnrestricted = currentUser != null && await currentUser.IsUnrestrictedAsync();
            var visibleRows = isUnrestricted
                ? rows
                : rows.Where(x => OrgScope.IsSharedRowVisibleTo(
                    currentUser?.OrgId,
                    currentUser?.EnterpriseId,
                    x.OrgId,
                    x.EnterpriseId));

            var items = visibleRows
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => new
                {
                    id = x.Id.ToString(),
                    fileName = x.FileName,
                    contentType = x.ContentType,
                    sizeBytes = x.SizeBytes,
                    createdAt = x.CreatedAt
                });
            return Ok<object>(items);
        }

        [ApiFunction(Route = "/{ownerType}/{ownerId}", Method = "POST", Description = "上传附件", CheckPermission = false)]
        public async Task<ApiResponse<object>> Upload(string ownerType, string ownerId, string? slot = null)
        {
            if (!AttachmentOwner.TryNormalize(ownerType, ownerId, out var type, out var id, out var error))
                return Fail<object>(error, "INVALID_OWNER");
            if (!AttachmentAccess.TryQualifyOwner(type, out type, out error))
                return Fail<object>(error, "INVALID_OWNER");
            var denied = await AttachmentAccess.CheckAsync(ServiceProvider, type, id, AttachmentAction.Upload);
            if (denied != null)
                return Fail<object>(denied, KnownErrorCodes.Forbidden);

            var file = HttpContext?.Request.Form.Files.FirstOrDefault();
            if (file == null || file.Length <= 0)
                return Fail<object>("请选择文件。", "NO_FILE");
            var options = await StorageSettings.GetAsync();

            if (!AttachmentOwner.TryReadOriginalFileName(file.FileName, out var fileName, out var nameError))
                return Fail<object>(nameError, "INVALID_FILE_NAME");

            var globalAllowed = FileStorageValues.Get(options.Values, nameof(FileStorageOptions.AllowedExtensions));
            var policyProviders = ServiceProvider.GetServices<IAttachmentPolicyProvider>();
            IReadOnlyList<SysAttachment> existingRows;
            using (DataAuthContext.LoadAll("宿主单据上传权限已校验，统计宿主已有附件数量"))
                existingRows = await Repo.GetListAsync(x => x.OwnerType == type && x.OwnerId == id);
            var ruleError = AttachmentUploadRules.Validate(
                qualifiedOwnerType: type,
                fileName: fileName,
                sizeBytes: file.Length,
                existingCount: existingRows.Count,
                globalMaxBytes: options.MaxBytes,
                globalAllowedExtensions: globalAllowed,
                providers: policyProviders);
            if (ruleError != null)
                return Fail<object>(ruleError, "INVALID_ATTACHMENT");

            var currentUser = ServiceProvider.GetService<ICurrentUserService>();
            var resolvedOrgId = OrgScope.OrGlobal(currentUser?.OrgId);
            var resolvedEnterpriseId = resolvedOrgId == IHasOrg.Global
                ? IHasOrg.Global
                : OrgScope.OrGlobal(currentUser?.EnterpriseId);
            var ext = Path.GetExtension(fileName).ToLowerInvariant();
            var row = new SysAttachment
            {
                Id = EntityRuntime.NextLongId(),
                OrgId = resolvedOrgId,
                EnterpriseId = resolvedEnterpriseId,
                OwnerType = type,
                OwnerId = id,
                Slot = string.IsNullOrWhiteSpace(slot) ? null : slot.Trim(),
                FileName = fileName,
                Extension = ext,
                ContentType = AttachmentOwner.ContentTypeFor(fileName),
                SizeBytes = file.Length
            };
            row.StorageKey = AttachmentOwner.NewStorageKey(type, id, row.Id, fileName);
            var putOptions = new FilePutOptions(row.ContentType, file.Length, Overwrite: false);
            await using var stream = file.OpenReadStream();
            if (Registry != null)
            {
                using var lease = await Registry.AcquireDefaultAsync(HttpContext?.RequestAborted ?? default);
                row.StorageProfile = lease.Profile;
                await lease.Store.PutAsync(row.StorageKey, stream, putOptions, HttpContext?.RequestAborted ?? default);
                try
                {
                    using (DataAuthContext.LoadAll("宿主单据上传权限已校验，写入附件记录"))
                        await Repo.InsertAsync(row);
                }
                catch
                {
                    await lease.Store.DeleteAsync(row.StorageKey);
                    throw;
                }
            }
            else
            {
                var store = FallbackStore ?? GetService<IFileStore>();
                await store.PutAsync(row.StorageKey, stream, putOptions, HttpContext?.RequestAborted ?? default);
                try
                {
                    using (DataAuthContext.LoadAll("宿主单据上传权限已校验，写入附件记录"))
                        await Repo.InsertAsync(row);
                }
                catch
                {
                    await store.DeleteAsync(row.StorageKey);
                    throw;
                }
            }

            return Ok<object>(new { id = row.Id.ToString(), fileName = row.FileName, sizeBytes = row.SizeBytes });
        }

        [ApiFunction(Route = "/file/{id}", Method = "GET", Description = "下载附件", CheckPermission = false)]
        public async Task<ApiResponse<object>> Download(string id, string? inline = null)
        {
            if (!TryReadId(id, out var key))
                return Fail<object>("附件不存在。", "NOT_FOUND");

            SysAttachment? row;
            using (DataAuthContext.LoadAll("按附件 Id 读取元数据后立即执行 AttachmentAccess 鉴权"))
                row = await Repo.FindAsync(key);
            if (row == null || string.IsNullOrWhiteSpace(row.StorageKey))
                return Fail<object>("附件不存在。", "NOT_FOUND");
            var denied = await AttachmentAccess.CheckAsync(ServiceProvider, row.OwnerType, row.OwnerId, AttachmentAction.View, row.OrgId);
            if (denied != null)
                return Fail<object>(denied, KnownErrorCodes.Forbidden);
            return await StreamAttachmentAsync(row, inline);
        }

        [ApiFunction(Route = "/file/{id}/ticket", Method = "POST", Description = "签发限时访问链接", CheckPermission = false)]
        public async Task<ApiResponse<object>> IssueTicket(string id, string? inline = null, int? ttlSeconds = null)
        {
            if (!TryReadId(id, out var key))
                return Fail<object>("附件不存在。", "NOT_FOUND");

            SysAttachment? row;
            using (DataAuthContext.LoadAll("按附件 Id 读取元数据后立即执行 AttachmentAccess 鉴权"))
                row = await Repo.FindAsync(key);
            if (row == null || string.IsNullOrWhiteSpace(row.StorageKey))
                return Fail<object>("附件不存在。", "NOT_FOUND");
            var denied = await AttachmentAccess.CheckAsync(ServiceProvider, row.OwnerType, row.OwnerId, AttachmentAction.View, row.OrgId);
            if (denied != null)
                return Fail<object>(denied, KnownErrorCodes.Forbidden);

            var options = await StorageSettings.GetAsync();
            var configuredTtl = AttachmentAccessTicketService.DefaultTtlSeconds;
            var rawTtl = FileStorageValues.Get(options.Values, nameof(FileStorageOptions.SignedUrlTtlSeconds));
            if (int.TryParse(rawTtl, out var parsedTtl) && parsedTtl > 0)
                configuredTtl = parsedTtl;
            var effectiveSeconds = Math.Clamp(ttlSeconds is > 0 ? Math.Min(ttlSeconds.Value, configuredTtl) : configuredTtl,
                1, AttachmentAccessTicketService.MaxTtlSeconds);

            var wantInline = string.Equals(inline, "1", StringComparison.OrdinalIgnoreCase) && AttachmentOwner.CanInline(row.FileName);
            var ticketService = ServiceProvider.GetService<IAttachmentAccessTicketService>() ?? new AttachmentAccessTicketService();
            var userId = ServiceProvider.GetService<ICurrentUserService>()?.UserId ?? string.Empty;
            var ticket = ticketService.Issue(row.Id, wantInline, userId, TimeSpan.FromSeconds(effectiveSeconds));
            var url = $"/api/attachments/signed/{Uri.EscapeDataString(ticket)}";
            return Ok<object>(new { url, ticket, expiresInSeconds = effectiveSeconds });
        }

        [ApiFunction(Route = "/signed/{ticket}", Method = "GET", Description = "凭限时签名访问附件", AllowAnonymous = true, CheckPermission = false)]
        public async Task<ApiResponse<object>> DownloadSigned(string ticket)
        {
            var ticketService = ServiceProvider.GetService<IAttachmentAccessTicketService>() ?? new AttachmentAccessTicketService();
            if (!ticketService.TryVerify(ticket, out var payload) || payload == null)
                return Fail<object>("访问链接无效或已过期", KnownErrorCodes.Forbidden);

            SysAttachment? row;
            using (DataAuthContext.LoadAll("限时签名票据已通过验签，按附件 Id 读取元数据"))
                row = await Repo.FindAsync(payload.AttachmentId);
            if (row == null || string.IsNullOrWhiteSpace(row.StorageKey))
                return Fail<object>("附件不存在。", "NOT_FOUND");

            return await StreamAttachmentAsync(row, payload.Inline ? "1" : null);
        }

        private async Task<ApiResponse<object>> StreamAttachmentAsync(SysAttachment row, string? inline)
        {
            if (HttpContext == null)
                return Fail<object>("文件不存在。", "NOT_FOUND");
            using var lease = Registry != null
                ? await Registry.AcquireAsync(row.StorageProfile, HttpContext.RequestAborted)
                : null;
            var store = lease?.Store ?? FallbackStore ?? GetService<IFileStore>();
            await using var read = await store.OpenReadAsync(row.StorageKey, HttpContext.RequestAborted);
            if (read == null)
                return Fail<object>("文件不存在。", "NOT_FOUND");

            // 类型按文件名重新判定（旧数据里存的客户端类型不可信）；非白名单类型强制下载。
            var contentType = AttachmentOwner.ContentTypeFor(row.FileName);
            var disposition = string.Equals(inline, "1", StringComparison.OrdinalIgnoreCase) && AttachmentOwner.CanInline(row.FileName)
                ? "inline"
                : "attachment";
            HttpContext.Response.ContentType = contentType;
            if (read.Entry.Length >= 0)
                HttpContext.Response.ContentLength = read.Entry.Length;
            if (!string.IsNullOrWhiteSpace(read.Entry.ETag))
                HttpContext.Response.Headers["ETag"] = read.Entry.ETag;
            HttpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
            HttpContext.Response.Headers["Content-Disposition"] =
                $"{disposition}; filename*=UTF-8''{Uri.EscapeDataString(row.FileName)}";
            await read.Content.CopyToAsync(HttpContext.Response.Body, HttpContext.RequestAborted);
            return Ok<object>(new { success = true });
        }

        [ApiFunction(Route = "/{id}", Method = "DELETE", Description = "删除附件", CheckPermission = false)]
        public async Task<ApiResponse<object>> Delete(string id)
        {
            if (!long.TryParse(id, out var key) || key == 0)
                return Fail<object>("附件不存在。", "NOT_FOUND");

            SysAttachment? row;
            using (DataAuthContext.LoadAll("按附件 Id 读取元数据后立即执行 AttachmentAccess 删除鉴权"))
                row = await Repo.FindAsync(key);
            if (row == null)
                return Fail<object>("附件不存在。", "NOT_FOUND");
            var denied = await AttachmentAccess.CheckAsync(ServiceProvider, row.OwnerType, row.OwnerId, AttachmentAction.Delete, row.OrgId);
            if (denied != null)
                return Fail<object>(denied, KnownErrorCodes.Forbidden);

            using (DataAuthContext.LoadAll("附件删除权限与单据守卫已通过，删除附件记录"))
                await Repo.DeleteAsync(row);
            if (!string.IsNullOrWhiteSpace(row.StorageKey))
            {
                try
                {
                    if (Registry != null)
                    {
                        using var lease = await Registry.AcquireAsync(row.StorageProfile);
                        await lease.Store.DeleteAsync(row.StorageKey);
                    }
                    else
                    {
                        await (FallbackStore ?? GetService<IFileStore>()).DeleteAsync(row.StorageKey);
                    }
                }
                catch (Exception ex)
                {
                    var logger = ServiceProvider.GetService<Microsoft.Extensions.Logging.ILoggerFactory>()?.CreateLogger(nameof(AttachmentEndpoint));
                    logger?.LogWarning(ex, "附件数据库记录已删除，但物理文件清理失败：{StorageKey}", row.StorageKey);
                }
            }
            return Ok<object>(new { success = true });
        }

        private static bool TryReadId(string id, out long key)
            => long.TryParse(id, out key) && key != 0;
    }
}

using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Commands;
using ACLPlugins.Core.Components;
using ACLPlugins.Data;
using ACLPlugins.Data.Files;
using Microsoft.AspNetCore.Components;

namespace ACLPlugins.Core.Foundation.Attachments;

[Command(
    Name = "AttachmentPreview",
    Label = "预览附件",
    RequiresBlazorCircuit = true)]
public sealed class AttachmentPreviewHandler : ICommandHandler, ICommandAuthorization
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IRepository<SysAttachment> _repo;
    private readonly IFileStore? _fallbackStore;
    private readonly IFileStoreRegistry? _registry;
    private readonly IAclDrawerService _drawer;
    private readonly IServiceProvider _services;
    private readonly IClientErrorMapper _errorMapper;
    private readonly ILogger _logger;

    public AttachmentPreviewHandler(IRepository<SysAttachment> repo, IFileStore store, IAclDrawerService drawer, IServiceProvider services,
        IClientErrorMapper? errorMapper = null, ILogger<AttachmentPreviewHandler>? logger = null, IFileStoreRegistry? registry = null)
    {
        _repo = repo;
        _fallbackStore = store;
        _registry = registry ?? (services.GetService(typeof(IFileStoreRegistry)) as IFileStoreRegistry);
        _drawer = drawer;
        _services = services;
        _errorMapper = errorMapper ?? ACLPlugins.Abstractions.Routing.ClientErrorMappers.Required(services);
        _logger = logger ?? NullLogger<AttachmentPreviewHandler>.Instance;
    }

    /// <summary>预览等同下载：按附件宿主的查看权限和数据范围判断。</summary>
    public async Task<string?> AuthorizeAsync(string payloadJson)
    {
        var row = await FindAsync(payloadJson);
        if (row == null) return null; // 不存在由 HandleAsync 报“附件不存在”，不泄露权限信息。
        return await AttachmentAccess.CheckAsync(_services, row.OwnerType, row.OwnerId, AttachmentAction.View, row.OrgId);
    }

    private async Task<SysAttachment?> FindAsync(string payloadJson)
    {
        var payload = JsonSerializer.Deserialize<Payload>(string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson, JsonOptions);
        if (payload == null || !long.TryParse(payload.Id, out var id) || id == 0)
            return null;
        using (ACLPlugins.Security.DataAuthContext.LoadAll("预览前按附件 Id 读取元数据，权限由 AuthorizeAsync 校验"))
            return await _repo.FindAsync(id);
    }

    public async Task<object?> HandleAsync(string payloadJson)
    {
        var row = await FindAsync(payloadJson);
        if (row == null || string.IsNullOrWhiteSpace(row.StorageKey))
            return CommandResult.Fail("附件不存在。");
        using var lease = _registry != null ? await _registry.AcquireAsync(row.StorageProfile) : null;
        var store = lease?.Store ?? _fallbackStore;
        if (store == null || !await store.ExistsAsync(row.StorageKey))
            return CommandResult.Fail("文件不存在。");

        var kind = AttachmentPreviewKind.Resolve(row.FileName, row.ContentType);
        var model = new AttachmentPreviewModel
        {
            FileId = row.Id.ToString(),
            FileName = row.FileName,
            Kind = kind,
            Message = kind == "none" ? AttachmentPreviewKind.NoneMessage(row.FileName) : ""
        };

        const long maxExcelPreviewBytes = 10 * 1024 * 1024;
        if (kind == "excel")
        {
            if (row.SizeBytes > maxExcelPreviewBytes)
            {
                model.Kind = "none";
                model.Message = ACLPlugins.Abstractions.Localization.UiText.T(
                    typeof(AttachmentPreviewHandler).Assembly,
                    "文件超过 10 MB 预览限制，请下载查看");
            }
            else
            {
                try
                {
                    await using var buffer = new MemoryStream();
                    await store.CopyToAsync(row.StorageKey, buffer);
                    buffer.Position = 0;
                    var spreadsheet = SpreadsheetPreview.Read(buffer);
                    model.Truncated = spreadsheet.Truncated;
                    model.Sheets = spreadsheet.Sheets.Select(sheet => new AttachmentPreviewSheet
                    {
                        Name = sheet.Name,
                        Columns = sheet.Columns,
                        Rows = sheet.Rows
                    }).ToList();
                }
                catch (Exception ex)
                {
                    return CommandResult.FailMapped(_errorMapper, ex, "AttachmentPreviewHandler", _logger);
                }
            }
        }

        RenderFragment body = builder =>
        {
            builder.OpenComponent<AttachmentPreviewPanel>(0);
            builder.AddComponentParameter(1, nameof(AttachmentPreviewPanel.Content), model);
            builder.CloseComponent();
        };
        await _drawer.ShowAsync(model.FileName, body);
        return CommandResult.Ok();
    }

    private sealed class Payload
    {
        public string? Id { get; set; }
    }
}

using System.Text.Json;
using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ACLPlugins.Commands;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Data.Services;
using ACLPlugins.Runtime.Services;
using ACLPlugins.Runtime.Services.Shell;
using ACLPlugins.Security;

namespace ACLPlugins.Runtime.Commands;

/// <summary>
/// 实体页标准保存（新增/修改/删除）统一走命令通道。
/// Save 权限码表示修改已有行；提交按钮本身不单独授权。
/// </summary>
[Command(Label = "保存")]
public sealed class EntityCrudHandler : ICommandHandler, ICommandPermissionSource
{
    private readonly IServiceProvider _sp;
    private readonly IClientErrorMapper _errorMapper;
    private readonly ILogger _logger;

    public EntityCrudHandler(IServiceProvider sp, ShellScopeHolder? shellHolder = null,
        IClientErrorMapper? errorMapper = null, ILogger<EntityCrudHandler>? logger = null)
    {
        // 和 HTTP /api/data、ShellAwareServiceInvoker 一样：Shell 优先，Host 回落，合并 IEnumerable。
        _sp = shellHolder != null ? new CompositeServiceProvider(shellHolder.Services, sp) : sp;
        _errorMapper = errorMapper ?? ACLPlugins.Abstractions.Routing.ClientErrorMappers.Required(sp);
        _logger = logger ?? NullLogger<EntityCrudHandler>.Instance;
    }

    public IReadOnlyList<string> GetRequiredPermissions(string payloadJson)
    {
        if (!TryReadEnvelope(payloadJson, out var entity, out var root) || string.IsNullOrWhiteSpace(entity))
        {
            return Array.Empty<string>();
        }

        // 与 HandleAsync 执行时同一套解析；解析不了就要求全部三项权限（失败即拒）
        IEnumerable<string> actions = new[] { EntityPermission.Add, EntityPermission.Save, EntityPermission.Delete };
        if (EntityRegistry.ContainsEntity(entity))
        {
            try
            {
                var viewCode = ReadString(root, "viewCode") ?? ReadString(root, "ViewCode");
                actions = new DataOperations(_sp).ResolveBatchSaveActions(entity, root, viewCode).Select(EntityPermission.ActionName).Distinct();
            }
            catch (Exception ex) when (ex is JsonException or AppException)
            {
            }
        }
        return actions.Select(action => EntityPermission.For(entity, action)).ToList();
    }

    public async Task<object?> HandleAsync(string payloadJson)
    {
        if (!TryReadEnvelope(payloadJson, out var entity, out var root) || string.IsNullOrWhiteSpace(entity))
        {
            return CommandResult.Fail("缺少实体名");
        }

        if (!EntityRegistry.ContainsEntity(entity))
        {
            return CommandResult.Fail($"Entity {entity} is not registered.");
        }

        var viewCode = ReadString(root, "viewCode") ?? ReadString(root, "ViewCode");

        // 权限已在 Dispatcher 按 GetRequiredPermissions 校验
        try
        {
            var success = await new DataOperations(_sp).BatchSavePayloadAsync(entity, root, viewCode);
            return new { success };
        }
        catch (Exception ex)
        {
            var fail = CommandResult.FailMapped(_errorMapper, ex, "EntityCrudHandler", _logger);
            if (ex is EntityValidationException validation) fail.Data = validation.FieldErrors;
            return fail;
        }
    }

    private static bool TryReadEnvelope(string payloadJson, out string? entity, out JsonElement root)
    {
        entity = null;
        root = default;
        if (string.IsNullOrWhiteSpace(payloadJson)) return false;

        try
        {
            using var doc = JsonDocument.Parse(payloadJson);
            root = doc.RootElement.Clone();
            if (root.ValueKind != JsonValueKind.Object) return false;
            entity = ReadString(root, "entity") ?? ReadString(root, "Entity");
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

}

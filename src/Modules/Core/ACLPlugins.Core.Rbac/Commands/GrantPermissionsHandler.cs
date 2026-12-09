using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Commands;
using ACLPlugins.Core.Rbac.Models;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Commands
{
    /// <summary>
    /// 角色权限分配命令：打开 Blazor 弹窗并保存授权。
    /// 鉴权仅由 <see cref="CommandDispatcher"/> 根据 <see cref="PermissionCodes.RoleGrant"/> 执行。
    /// </summary>
    [Command(
        Label = "分配权限",
        PermissionCode = PermissionCodes.RoleGrant,
        RequiresBlazorCircuit = true)]
    public sealed class GrantPermissionsHandler : ICommandHandler
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly ISqlSugarClient _db;
        private readonly IRolePermissionAppService _rolePermissions;
        private readonly ICommandDialogHost _dialogHost;
        private readonly IClientErrorMapper _errorMapper;
        private readonly ILogger _logger;
        private readonly IPermissionImplications _implications;

        public GrantPermissionsHandler(
            ISqlSugarClient db,
            IRolePermissionAppService rolePermissions,
            ICommandDialogHost dialogHost,
            IClientErrorMapper errorMapper,
            ILogger<GrantPermissionsHandler>? logger = null,
            IPermissionImplications? implications = null)
        {
            _db = db;
            _implications = implications ?? new PermissionImplications();
            _rolePermissions = rolePermissions;
            _dialogHost = dialogHost;
            // Shell 必须已桥接 Host 的 IClientErrorMapper（BridgeHostSingleton）；勿再写成可选参数
            _errorMapper = errorMapper ?? throw new ArgumentNullException(nameof(errorMapper));
            _logger = logger ?? NullLogger<GrantPermissionsHandler>.Instance;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            GrantPermissionsPayload payload;
            try
            {
                payload = ParsePayload(payloadJson);
            }
            catch (ACLPlugins.Abstractions.Routing.InvalidRequestException ex)
            {
                // 载荷格式错：命令结果带码表的 code（INVALID_REQUEST），其余异常仍交给命令网关
                return CommandResult.FailMapped(_errorMapper, ex, nameof(GrantPermissionsHandler), _logger);
            }
            if (payload.RoleId <= 0)
            {
                return CommandResult.Fail("请先选择要分配权限的角色行");
            }

            var role = await _db.Queryable<SysRole>().InSingleAsync(payload.RoleId);
            if (role == null)
            {
                return CommandResult.Fail($"角色 ID={payload.RoleId} 不存在");
            }

            var roleName = string.IsNullOrWhiteSpace(payload.RoleName)
                ? role.RoleName ?? "当前角色"
                : payload.RoleName;

            // 异常交给命令网关的映射器（AppException 原文，其他固定文字）
            var tree = await _rolePermissions.GetPermissionTreeAsync();

            var grants = await _rolePermissions.GetRoleGrantsAsync(payload.RoleId);

            var model = new GrantPermissionsDialogModel
            {
                Implications = _implications,
                RoleId = payload.RoleId,
                RoleName = roleName,
                Tree = tree.ToList(),
                SelectedCodes = new HashSet<string>(grants, StringComparer.Ordinal)
            };

            var dialogResult = await _dialogHost.ShowGrantPermissionsAsync(model, new CommandDialogShowOptions
            {
                Title = $"权限分配 — {roleName}",
                PrimaryAction = "保存授权",
                SecondaryAction = "取消",
                Width = "1040px",
                TrapFocus = false,
                Modal = true,
                PreventDismissOnOverlayClick = true
            });

            if (dialogResult.Cancelled || dialogResult.Data is not GrantPermissionsDialogModel saved)
            {
                return CommandResult.Ok(new { cancelled = true });
            }

            // 异常交给命令网关（CommandDispatcher）的映射器，这里不 catch
            var grantedCount = await _rolePermissions.SaveRoleGrantsAsync(
                payload.RoleId,
                saved.SelectedCodes);

            return CommandResult.Success(
                $"成功为 [{roleName}] 分配 {grantedCount} 项权限",
                refresh: true);
        }

        private static GrantPermissionsPayload ParsePayload(string payloadJson)
        {
            if (string.IsNullOrWhiteSpace(payloadJson))
            {
                return new GrantPermissionsPayload();
            }

            try
            {
                using var doc = JsonDocument.Parse(payloadJson);
                var root = doc.RootElement;
                var payload = new GrantPermissionsPayload();

                if (root.TryGetProperty("roleId", out var roleIdEl) || root.TryGetProperty("RoleId", out roleIdEl))
                {
                    payload.RoleId = roleIdEl.ValueKind switch
                    {
                        JsonValueKind.Number => roleIdEl.GetInt64(),
                        JsonValueKind.String when long.TryParse(roleIdEl.GetString(), out var rid) => rid,
                        _ => 0
                    };
                }

                if (root.TryGetProperty("roleName", out var roleNameEl) || root.TryGetProperty("RoleName", out roleNameEl))
                {
                    payload.RoleName = roleNameEl.GetString();
                }

                return payload;
            }
            catch (JsonException)
            {
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("权限分配的参数格式不正确。");
            }
        }

        private sealed class GrantPermissionsPayload
        {
            public long RoleId { get; set; }
            public string? RoleName { get; set; }
        }
    }
}

using System.Reflection;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ACLPlugins.Commands;

/// <summary>
/// 命令调度器：仅从 DI 中已 <c>AddCommandHandler</c> 登记的处理器里查找并执行。
/// </summary>
public class CommandDispatcher : ICommandDispatcher
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ICurrentUserService? _currentUserService;
    private readonly ILogger<CommandDispatcher> _logger;
    private readonly IClientErrorMapper _errorMapper;

    public CommandDispatcher(
        IServiceProvider serviceProvider,
        ILogger<CommandDispatcher> logger,
        ICurrentUserService? currentUserService = null,
        IClientErrorMapper? errorMapper = null)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _currentUserService = currentUserService;
        _errorMapper = errorMapper ?? ACLPlugins.Abstractions.Routing.ClientErrorMappers.Required(serviceProvider);
    }

    public async Task<CommandResult> DispatchAsync(string commandName, string payloadJson)
    {
        // 命令边界：失败 / 部分失败的结果在这里统一填当前追踪号（处理器与业务服务不碰）
        var result = await DispatchCoreAsync(commandName, payloadJson);
        ACLPlugins.Abstractions.Routing.AclTrace.Stamp(result);
        ACLPlugins.Abstractions.Routing.AclTrace.Stamp(result.Data);
        return result;
    }

    private async Task<CommandResult> DispatchCoreAsync(string commandName, string payloadJson)
    {
        try
        {
            var handlerType = CommandHandlerMetadata.ResolveHandlerType(
                _serviceProvider.GetServices<ICommandHandlerDescriptor>(),
                commandName,
                (name, existing, incoming) => _logger.LogWarning(
                    "检测到命令名称冲突: '{CommandName}' 被 {Type1} 和 {Type2} 同时注册，建议使用模块前缀隔离！",
                    name, existing.FullName, incoming.FullName));

            if (handlerType == null)
            {
                _logger.LogWarning("未找到命令处理器: {CommandName}（请确认模块已调用 AddCommandHandler<>）", commandName);
                return CommandResult.Fail($"未注册的命令: {commandName}");
            }

            var attr = handlerType.GetCustomAttribute<CommandAttribute>();
            var allowAnonymous = attr?.AllowAnonymous ?? false;

            // 非匿名命令一律要求已登录：拿不到当前用户或用户 Id 为空时拒绝（fail closed），
            // 不能因为没有用户上下文就跳过鉴权。
            if (!allowAnonymous && (_currentUserService == null || string.IsNullOrWhiteSpace(_currentUserService.UserId)))
            {
                _logger.LogWarning("未登录请求尝试执行命令: {CommandName}", commandName);
                return CommandResult.Fail("请先登录", ACLPlugins.Abstractions.Routing.KnownErrorCodes.Unauthenticated);
            }

            // 登录校验之后再实例化处理器，未登录请求不触发任何处理器构造逻辑。
            var handler = (ICommandHandler)_serviceProvider.GetRequiredService(handlerType);

            if (!allowAnonymous && handler is ICommandAuthorization authorization)
            {
                var denied = await authorization.AuthorizeAsync(payloadJson);
                if (denied != null)
                {
                    _logger.LogWarning("用户 {User} 执行命令 {CommandName} 被拒绝: {Reason}",
                        _currentUserService?.UserName, commandName, denied);
                    return CommandResult.Fail(denied);
                }
            }
            else if (!allowAnonymous && _currentUserService != null)
            {
                IReadOnlyList<string> permCodes = handler is ICommandPermissionSource source
                    ? source.GetRequiredPermissions(payloadJson)
                    : new[] { attr?.PermissionCode ?? DerivePermissionCode(commandName, handlerType) };

                if (permCodes.Count == 0 || permCodes.Any(string.IsNullOrWhiteSpace))
                {
                    _logger.LogWarning("用户 {User} 尝试执行未声明权限的命令: {CommandName}",
                        _currentUserService.UserName, commandName);
                    return CommandResult.Fail(ACLPlugins.Abstractions.Routing.ForbiddenException.NoPermissionMessage, ACLPlugins.Abstractions.Routing.KnownErrorCodes.Forbidden);
                }

                foreach (var permCode in permCodes)
                {
                    var hasPerm = await _currentUserService.HasPermissionAsync(permCode);
                    if (!hasPerm)
                    {
                        _logger.LogWarning("用户 {User} 尝试执行无权限的命令: {CommandName} (权限码: {PermCode})",
                            _currentUserService.UserName, commandName, permCode);
                        return CommandResult.Fail(ACLPlugins.Abstractions.Routing.ForbiddenException.NoPermissionMessage, ACLPlugins.Abstractions.Routing.KnownErrorCodes.Forbidden);
                    }
                }
            }

            _logger.LogInformation("执行命令: {CommandName}, Handler: {HandlerType}", commandName, handlerType.Name);

            var result = await handler.HandleAsync(payloadJson);
            return CommandResult.Ok(result);
        }
        catch (Exception ex)
        {
            return CommandResult.FailMapped(_errorMapper, ex, "CommandDispatcher", _logger);
        }
    }

    private static string DerivePermissionCode(string commandName, Type handlerType)
    {
        var rawName = handlerType.Name.EndsWith("Handler", StringComparison.Ordinal)
            ? handlerType.Name[..^"Handler".Length]
            : handlerType.Name;
        return PermissionCodes.ForAction(
            PermissionCodes.ModuleFromAssembly(handlerType.Assembly),
            "Command",
            rawName);
    }
}

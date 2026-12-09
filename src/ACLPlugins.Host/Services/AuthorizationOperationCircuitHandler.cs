using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Runtime.Services.Shell;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace ACLPlugins.Host.Services;

/// <summary>
/// 为 Blazor 连接的每次入站活动开启 <see cref="AuthorizationOperation"/> 边界并绑定 <see cref="AppServices.Current"/> 到页面会话的插件作用域。
/// 授权快照按入站活动隔离，插件服务则复用整个页面会话的 <see cref="ShellScopeHolder"/>。
/// </summary>
public sealed class AuthorizationOperationCircuitHandler(
    ShellScopeHolder shellScope,
    ACLPlugins.Abstractions.Routing.IClientErrorMapper errorMapper,
    Microsoft.Extensions.Logging.ILogger<AuthorizationOperationCircuitHandler> logger) : CircuitHandler
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next)
        => async context =>
        {
            using var trace = ACLPlugins.Abstractions.Routing.AclTrace.StartOperation("ACL.CircuitActivity");
            var previous = AppServices.Current;
            using (AuthorizationOperation.Begin())
            {
                try
                {
                    AppServices.Current = shellScope.TryGetServices(out var shellServices) ? shellServices : previous;
                    await next(context);
                }
                catch (Exception ex)
                {
                    errorMapper.Map(ex, new ACLPlugins.Abstractions.Routing.ClientErrorContext("Circuit", null), logger);
                    throw;
                }
                finally
                {
                    AppServices.Current = previous;
                }
            }
        };
}

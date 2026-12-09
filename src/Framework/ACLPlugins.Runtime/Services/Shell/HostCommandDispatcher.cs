using System;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Commands;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// 宿主侧的命令调度器：处理器从 Host 与给定的插件作用域里一起找，处理器和它的依赖都从这个插件作用域解析。
    /// </summary>
    public static class HostCommandDispatcher
    {
        public static ICommandDispatcher Create(IServiceProvider host, IServiceProvider shell)
        {
            ArgumentNullException.ThrowIfNull(shell);
            return Create(host, () => shell);
        }

        internal static ICommandDispatcher Create(IServiceProvider host, Func<IServiceProvider> shell) =>
            new CommandDispatcher(
                new ShellHostCommandServiceProvider(host, shell),
                host.GetRequiredService<ILogger<CommandDispatcher>>(),
                host.GetService<ICurrentUserService>(),
                host.GetRequiredService<IClientErrorMapper>());
    }
}

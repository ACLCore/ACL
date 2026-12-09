using System;
using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// Host 命令调度器的服务提供者：合并 Host 与 Shell 已注册的 <see cref="ICommandHandler"/>。
    /// </summary>
    internal sealed class ShellHostCommandServiceProvider : IServiceProvider
    {
        private readonly IServiceProvider _host;
        private readonly Func<IServiceProvider> _shell;

        public ShellHostCommandServiceProvider(IServiceProvider host, Func<IServiceProvider> shell)
        {
            _host = host;
            _shell = shell;
        }

        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IEnumerable<ICommandHandlerDescriptor>))
            {
                var host = _host.GetServices<ICommandHandlerDescriptor>();
                var shell = _shell().GetServices<ICommandHandlerDescriptor>();
                return host.Concat(shell).ToList();
            }

            var fromShell = _shell().GetService(serviceType);
            if (fromShell != null)
            {
                return fromShell;
            }

            return _host.GetService(serviceType);
        }
    }
}

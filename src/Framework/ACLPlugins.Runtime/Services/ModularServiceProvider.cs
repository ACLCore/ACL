using System;

namespace ACLPlugins.Runtime.Services
{
    public class ModularServiceProvider : IServiceProvider
    {
        private readonly IServiceProvider _pluginProvider;
        private readonly IServiceProvider _hostProvider;

        public ModularServiceProvider(IServiceProvider pluginProvider, IServiceProvider hostProvider)
        {
            _pluginProvider = pluginProvider;
            _hostProvider = hostProvider;
        }

        public object? GetService(Type serviceType)
        {
            // Try to resolve from plugin's isolated container first
            var service = _pluginProvider.GetService(serviceType);
            if (service != null)
            {
                return service;
            }

            // Fallback to the host's container
            return _hostProvider.GetService(serviceType);
        }
    }
}

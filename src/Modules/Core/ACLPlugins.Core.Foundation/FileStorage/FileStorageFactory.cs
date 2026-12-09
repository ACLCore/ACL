using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    public static class FileStorageFactory
    {
        public static IFileStore Create(IConfiguration configuration, IWebHostEnvironment env)
        {
            var snapshot = FileStorageValues.FromConfiguration(configuration);
            return Create(snapshot.Values, env);
        }

        public static IFileStore Create(FileStorageOptions options, IWebHostEnvironment env)
            => Create(FileStorageValues.FromOptions(options), env);

        public static IFileStore Create(
            IReadOnlyDictionary<string, string?> values,
            IWebHostEnvironment env,
            IEnumerable<IFileStorageProvider>? providers = null)
        {
            using var services = new ServiceCollection()
                .AddSingleton(env)
                .BuildServiceProvider();
            return FileStorageResolver.Create(providers ?? BuiltinFileStorageProviders.All, values, services);
        }
    }

    public static class FileStorageResolver
    {
        public static IFileStore Create(
            IEnumerable<IFileStorageProvider> providers,
            IReadOnlyDictionary<string, string?> values,
            IServiceProvider services)
        {
            var key = FileStorageValues.Get(values, "Provider");
            if (string.IsNullOrWhiteSpace(key))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("未指定存储提供者。");

            var provider = providers.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"未注册的存储提供者：{key}");
            provider.Validate(values);
            return provider.Create(values, services);
        }
    }
}

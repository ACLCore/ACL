using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    public sealed class LocalFileStorageProvider : IFileStorageProvider
    {
        public string Key => "Local";
        public string Label => "本地磁盘";
        public int Order => 10;
        public IReadOnlyList<FileStorageField> Fields { get; } =
        [
            new() { Key = "LocalRoot", Label = "本地目录", DefaultValue = FileStorageOptions.DefaultLocalRoot }
        ];

        public void Validate(IReadOnlyDictionary<string, string?> values) { }

        public IFileStore Create(IReadOnlyDictionary<string, string?> values, IServiceProvider services)
        {
            var raw = FileStorageValues.Get(values, "LocalRoot");
            var root = string.IsNullOrWhiteSpace(raw) ? FileStorageOptions.DefaultLocalRoot : raw.Trim();
            if (!Path.IsPathRooted(root))
            {
                var contentRoot = services.GetService<IWebHostEnvironment>()?.ContentRootPath
                    ?? Directory.GetCurrentDirectory();
                root = Path.GetFullPath(Path.Combine(contentRoot, root));
            }
            return new LocalFileStore(root);
        }
    }
}

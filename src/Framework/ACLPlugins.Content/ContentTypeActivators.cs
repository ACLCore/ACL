using ACLPlugins.Content;
using ACLPlugins.Content.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ACLPlugins.Core.Content
{
    /// <summary>按部件名 / 字段名找到 C# 类型；没登记的名字回退到裸 ContentPart / ContentField，让管理员建的部件也能实例化。</summary>
    public sealed class ContentTypeActivators
    {
        private readonly ContentOptions _options;

        public ContentTypeActivators(IOptions<ContentOptions> options)
        {
            _options = options.Value;
        }

        public Type GetPartType(string partName) => _options.FindPartType(partName) ?? typeof(ContentPart);

        public Type GetFieldType(string fieldName) => _options.FindFieldType(fieldName) ?? typeof(ContentField);

        public bool IsRegisteredPart(string partName) => _options.FindPartType(partName) != null;

        public bool IsRegisteredField(string fieldName) => _options.FindFieldType(fieldName) != null;

        public Type? FindSiteSettingsType(string section)
            => _options.ContentPartOptions
                .FirstOrDefault(o => o.SettingsDisplayName != null && o.Type.Name == section)?.Type;
    }

    /// <summary>按部件名 / 字段名解析登记过的处理器实例。</summary>
    public sealed class ContentHandlerResolver
    {
        private readonly ContentOptions _options;
        private readonly IServiceProvider _serviceProvider;

        public ContentHandlerResolver(IOptions<ContentOptions> options, IServiceProvider serviceProvider)
        {
            _options = options.Value;
            _serviceProvider = serviceProvider;
        }

        public IReadOnlyList<IContentPartHandler> GetPartHandlers(string partName)
        {
            var option = _options.ContentPartOptions.FirstOrDefault(o => o.Type.Name == partName);
            if (option == null || option.Handlers.Count == 0) return Array.Empty<IContentPartHandler>();
            return option.Handlers.Select(t => (IContentPartHandler)_serviceProvider.GetRequiredService(t)).ToList();
        }

        public IReadOnlyList<IContentFieldHandler> GetFieldHandlers(string fieldName)
        {
            var option = _options.ContentFieldOptions.FirstOrDefault(o => o.Type.Name == fieldName);
            if (option == null || option.Handlers.Count == 0) return Array.Empty<IContentFieldHandler>();
            return option.Handlers.Select(t => (IContentFieldHandler)_serviceProvider.GetRequiredService(t)).ToList();
        }
    }
}

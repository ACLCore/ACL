using ACLPlugins.Content.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ACLPlugins.Content
{
    /// <summary>代码里登记的部件类型与字段类型，按类名索引。没登记的名字实例化成裸 ContentPart / ContentField。</summary>
    public class ContentOptions
    {
        private readonly Dictionary<string, ContentTypeOption> _parts = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ContentTypeOption> _fields = new(StringComparer.Ordinal);

        public IReadOnlyCollection<ContentTypeOption> ContentPartOptions => _parts.Values;
        public IReadOnlyCollection<ContentTypeOption> ContentFieldOptions => _fields.Values;

        public ContentTypeOption GetOrAddContentPart(Type partType)
        {
            if (!typeof(ContentPart).IsAssignableFrom(partType))
                throw new ArgumentException($"{partType.FullName} 不是 ContentPart。", nameof(partType));

            if (!_parts.TryGetValue(partType.Name, out var option))
            {
                option = new ContentTypeOption(partType);
                _parts[partType.Name] = option;
            }
            else if (option.Type != partType)
            {
                throw new InvalidOperationException(
                    $"部件名 {partType.Name} 已被 {option.Type.FullName} 占用，{partType.FullName} 需要换个类名：部件名就是存储里的键。");
            }

            return option;
        }

        public ContentTypeOption GetOrAddContentField(Type fieldType)
        {
            if (!typeof(ContentField).IsAssignableFrom(fieldType))
                throw new ArgumentException($"{fieldType.FullName} 不是 ContentField。", nameof(fieldType));

            if (!_fields.TryGetValue(fieldType.Name, out var option))
            {
                option = new ContentTypeOption(fieldType);
                _fields[fieldType.Name] = option;
            }
            else if (option.Type != fieldType)
            {
                throw new InvalidOperationException(
                    $"字段名 {fieldType.Name} 已被 {option.Type.FullName} 占用，{fieldType.FullName} 需要换个类名：字段名就是存储里的键。");
            }

            return option;
        }

        public Type? FindPartType(string partName) => _parts.TryGetValue(partName, out var o) ? o.Type : null;
        public Type? FindFieldType(string fieldName) => _fields.TryGetValue(fieldName, out var o) ? o.Type : null;
    }

    public class ContentTypeOption
    {
        private readonly List<Type> _handlers = new();

        public ContentTypeOption(Type type)
        {
            Type = type;
        }

        public Type Type { get; }
        public IReadOnlyList<Type> Handlers => _handlers;

        /// <summary>作为系统设置节出现在系统设置页时的名称；null 表示不是设置节。</summary>
        public string? SettingsDisplayName { get; set; }
        public string? SettingsDescription { get; set; }

        /// <summary>设置节的分组元数据。</summary>
        public string? SettingsGroup { get; set; }

        public void AddHandler(Type handlerType)
        {
            if (!_handlers.Contains(handlerType))
                _handlers.Add(handlerType);
        }
    }

    /// <summary>登记部件 / 字段类型及其处理器。</summary>
    public static class ContentServiceCollectionExtensions
    {
        public static ContentPartOptionBuilder AddContentPart<TContentPart>(this IServiceCollection services) where TContentPart : ContentPart
        {
            services.Configure<ContentOptions>(o => o.GetOrAddContentPart(typeof(TContentPart)));
            return new ContentPartOptionBuilder(services, typeof(TContentPart));
        }

        public static ContentFieldOptionBuilder AddContentField<TContentField>(this IServiceCollection services) where TContentField : ContentField
        {
            services.Configure<ContentOptions>(o => o.GetOrAddContentField(typeof(TContentField)));
            return new ContentFieldOptionBuilder(services, typeof(TContentField));
        }

        public static IServiceCollection AddContentHandler<THandler>(this IServiceCollection services) where THandler : class, IContentHandler
        {
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentHandler, THandler>());
            return services;
        }
    }

    public class ContentPartOptionBuilder
    {
        public ContentPartOptionBuilder(IServiceCollection services, Type partType)
        {
            Services = services;
            PartType = partType;
        }

        public IServiceCollection Services { get; }
        public Type PartType { get; }

        /// <summary>声明这个部件是一节系统设置，参数设置页按这里的名称列出它。</summary>
        public ContentPartOptionBuilder AsSiteSettings(string displayName, string? description = null)
            => ApplySiteSettings(displayName, description, null);

        /// <summary>同上，并放进参数页的分组。</summary>
        public ContentPartOptionBuilder AsSiteSettings(string displayName, string? description, string? group)
            => ApplySiteSettings(displayName, description, group);

        private ContentPartOptionBuilder ApplySiteSettings(string displayName, string? description, string? group)
        {
            Services.Configure<ContentOptions>(o =>
            {
                var option = o.GetOrAddContentPart(PartType);
                option.SettingsDisplayName = displayName;
                option.SettingsDescription = description;
                option.SettingsGroup = string.IsNullOrWhiteSpace(group) ? null : group.Trim();
            });
            return this;
        }

        public ContentPartOptionBuilder AddHandler<THandler>() where THandler : class, IContentPartHandler
        {
            Services.TryAddScoped<THandler>();
            Services.Configure<ContentOptions>(o => o.GetOrAddContentPart(PartType).AddHandler(typeof(THandler)));
            return this;
        }
    }

    public class ContentFieldOptionBuilder
    {
        public ContentFieldOptionBuilder(IServiceCollection services, Type fieldType)
        {
            Services = services;
            FieldType = fieldType;
        }

        public IServiceCollection Services { get; }
        public Type FieldType { get; }

        public ContentFieldOptionBuilder AddHandler<THandler>() where THandler : class, IContentFieldHandler
        {
            Services.TryAddScoped<THandler>();
            Services.Configure<ContentOptions>(o => o.GetOrAddContentField(FieldType).AddHandler(typeof(THandler)));
            return this;
        }
    }
}

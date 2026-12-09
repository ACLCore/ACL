using System.Text.Json.Nodes;
using ACLPlugins.Content.Settings;

namespace ACLPlugins.Content.Metadata.Builders
{
    /// <summary>在已有类型定义基础上改出一份新定义。设置以 JSON 深拷贝持有，不污染旧定义。</summary>
    public class ContentTypeDefinitionBuilder
    {
        private string _name;
        private string? _displayName;
        private readonly JsonObject _settings;
        private readonly List<ContentTypePartDefinition> _parts;

        public ContentTypeDefinitionBuilder() : this(new ContentTypeDefinition(string.Empty, string.Empty))
        {
        }

        public ContentTypeDefinitionBuilder(ContentTypeDefinition? existing)
        {
            existing ??= new ContentTypeDefinition(string.Empty, string.Empty);
            _name = existing.Name;
            _displayName = existing.DisplayName;
            _settings = (JsonObject)existing.Settings.DeepClone();
            _parts = existing.Parts
                .Select(p => new ContentTypePartDefinition(p.Name, p.PartDefinition, (JsonObject)p.Settings.DeepClone()))
                .ToList();
        }

        public string Name => _name;

        public ContentTypeDefinitionBuilder Named(string name)
        {
            _name = name;
            return this;
        }

        public ContentTypeDefinitionBuilder DisplayedAs(string displayName)
        {
            _displayName = displayName;
            return this;
        }

        public ContentTypeDefinitionBuilder WithSettings<T>(T settings) where T : class
        {
            _settings[typeof(T).Name] = ContentJson.ToJsonObject(settings, typeof(T));
            return this;
        }

        public ContentTypeDefinitionBuilder MergeSettings<T>(Action<T> setting) where T : class, new()
        {
            var current = ContentJson.ToObject<T>(_settings[typeof(T).Name]) ?? new T();
            setting(current);
            return WithSettings(current);
        }

        /// <summary>快捷：Creatable / Listable 等常用标记。</summary>
        public ContentTypeDefinitionBuilder Creatable(bool creatable = true) => MergeSettings<ContentTypeSettings>(s => s.Creatable = creatable);
        public ContentTypeDefinitionBuilder Listable(bool listable = true) => MergeSettings<ContentTypeSettings>(s => s.Listable = listable);
        public ContentTypeDefinitionBuilder WithDescription(string? description) => MergeSettings<ContentTypeSettings>(s => s.Description = description);
        public ContentTypeDefinitionBuilder WithCategory(string? category) => MergeSettings<ContentTypeSettings>(s => s.Category = category);

        /// <summary>把模型放进一个分组。分组编码写在 Category 上，由定义存储落到 SYS_CONTENT_GROUP。</summary>
        public ContentTypeDefinitionBuilder WithGroup(string? group) => MergeSettings<ContentTypeSettings>(s => s.Category = group);
        public ContentTypeDefinitionBuilder SystemDefined(bool systemDefined = true) => MergeSettings<ContentSettings>(s => s.IsSystemDefined = systemDefined);

        public ContentTypeDefinitionBuilder RemovePart(string name)
        {
            _parts.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            return this;
        }

        /// <summary>按部件名挂接（挂接名 = 部件名）。</summary>
        public ContentTypeDefinitionBuilder WithPart(string partName)
            => WithPart(partName, partName, _ => { });

        public ContentTypeDefinitionBuilder WithPart(string partName, Action<ContentTypePartDefinitionBuilder> configuration)
            => WithPart(partName, partName, configuration);

        /// <summary>用自定义挂接名挂接一个（Reusable）部件。</summary>
        public ContentTypeDefinitionBuilder WithPart(string name, string partName, Action<ContentTypePartDefinitionBuilder> configuration)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentException.ThrowIfNullOrWhiteSpace(partName);

            var existing = _parts.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            ContentTypePartDefinitionBuilder builder;
            if (existing != null)
            {
                _parts.Remove(existing);
                // 部件定义以本次指定的名字为准：挂接名相同但部件换了也能表达
                var partDefinition = string.Equals(existing.PartDefinition.Name, partName, StringComparison.OrdinalIgnoreCase)
                    ? existing.PartDefinition
                    : new ContentPartDefinition(partName);
                builder = new ContentTypePartDefinitionBuilder(new ContentTypePartDefinition(name, partDefinition, existing.Settings));
            }
            else
            {
                builder = new ContentTypePartDefinitionBuilder(new ContentTypePartDefinition(name, new ContentPartDefinition(partName), null));
            }

            configuration(builder);
            _parts.Add(builder.Build());
            return this;
        }

        public ContentTypeDefinitionBuilder WithPart<TPart>() where TPart : ContentPart
            => WithPart(typeof(TPart).Name);

        public ContentTypeDefinitionBuilder WithPart<TPart>(Action<ContentTypePartDefinitionBuilder> configuration) where TPart : ContentPart
            => WithPart(typeof(TPart).Name, configuration);

        public ContentTypeDefinitionBuilder WithPart<TPart>(string name, Action<ContentTypePartDefinitionBuilder> configuration) where TPart : ContentPart
            => WithPart(name, typeof(TPart).Name, configuration);

        public ContentTypeDefinition Build()
        {
            if (string.IsNullOrWhiteSpace(_name))
                throw new InvalidOperationException("内容类型必须有名字。");

            return new ContentTypeDefinition(_name, _displayName, _parts, _settings);
        }
    }

    public class ContentTypePartDefinitionBuilder
    {
        private readonly string _name;
        private readonly ContentPartDefinition _partDefinition;
        private readonly JsonObject _settings;

        public ContentTypePartDefinitionBuilder(ContentTypePartDefinition part)
        {
            _name = part.Name;
            _partDefinition = part.PartDefinition;
            _settings = (JsonObject)part.Settings.DeepClone();
        }

        public string Name => _name;
        public string PartName => _partDefinition.Name;

        public ContentTypePartDefinitionBuilder WithSettings<T>(T settings) where T : class
        {
            _settings[typeof(T).Name] = ContentJson.ToJsonObject(settings, typeof(T));
            return this;
        }

        public ContentTypePartDefinitionBuilder MergeSettings<T>(Action<T> setting) where T : class, new()
        {
            var current = ContentJson.ToObject<T>(_settings[typeof(T).Name]) ?? new T();
            setting(current);
            return WithSettings(current);
        }

        public ContentTypePartDefinitionBuilder WithDisplayName(string? displayName) => MergeSettings<ContentTypePartSettings>(s => s.DisplayName = displayName);
        public ContentTypePartDefinitionBuilder WithDescription(string? description) => MergeSettings<ContentTypePartSettings>(s => s.Description = description);
        public ContentTypePartDefinitionBuilder WithPosition(string? position) => MergeSettings<ContentTypePartSettings>(s => s.Position = position);

        public ContentTypePartDefinition Build() => new(_name, _partDefinition, _settings);
    }
}

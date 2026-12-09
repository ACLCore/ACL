using System.Text.Json.Nodes;
using ACLPlugins.Content.Settings;

namespace ACLPlugins.Content.Metadata.Builders
{
    public class ContentPartDefinitionBuilder
    {
        private string _name;
        private readonly JsonObject _settings;
        private readonly List<ContentPartFieldDefinition> _fields;

        public ContentPartDefinitionBuilder() : this(null)
        {
        }

        public ContentPartDefinitionBuilder(ContentPartDefinition? existing)
        {
            existing ??= new ContentPartDefinition(string.Empty);
            _name = existing.Name;
            _settings = (JsonObject)existing.Settings.DeepClone();
            _fields = existing.Fields
                .Select(f => new ContentPartFieldDefinition(f.FieldDefinition, f.Name, (JsonObject)f.Settings.DeepClone()) { Id = f.Id })
                .ToList();
        }

        public string Name => _name;

        public ContentPartDefinitionBuilder Named(string name)
        {
            _name = name;
            return this;
        }

        public ContentPartDefinitionBuilder WithSettings<T>(T settings) where T : class
        {
            _settings[typeof(T).Name] = ContentJson.ToJsonObject(settings, typeof(T));
            return this;
        }

        public ContentPartDefinitionBuilder MergeSettings<T>(Action<T> setting) where T : class, new()
        {
            var current = ContentJson.ToObject<T>(_settings[typeof(T).Name]) ?? new T();
            setting(current);
            return WithSettings(current);
        }

        public ContentPartDefinitionBuilder Attachable(bool attachable = true) => MergeSettings<ContentPartSettings>(s => s.Attachable = attachable);
        public ContentPartDefinitionBuilder Reusable(bool reusable = true) => MergeSettings<ContentPartSettings>(s => s.Reusable = reusable);
        public ContentPartDefinitionBuilder WithDisplayName(string? displayName) => MergeSettings<ContentPartSettings>(s => s.DisplayName = displayName);
        public ContentPartDefinitionBuilder WithDescription(string? description) => MergeSettings<ContentPartSettings>(s => s.Description = description);
        public ContentPartDefinitionBuilder SystemDefined(bool systemDefined = true) => MergeSettings<ContentSettings>(s => s.IsSystemDefined = systemDefined);

        public ContentPartDefinitionBuilder RemoveField(string fieldName)
        {
            _fields.RemoveAll(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase));
            return this;
        }

        /// <summary>挂一个字段；已存在同名字段时在其基础上修改。</summary>
        public ContentPartDefinitionBuilder WithField(string fieldName, Action<ContentPartFieldDefinitionBuilder> configuration)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);

            var existing = _fields.FirstOrDefault(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase));
            ContentPartFieldDefinitionBuilder builder;
            if (existing != null)
            {
                _fields.Remove(existing);
                builder = new ContentPartFieldDefinitionBuilder(existing);
            }
            else
            {
                builder = new ContentPartFieldDefinitionBuilder(new ContentPartFieldDefinition(new ContentFieldDefinition(string.Empty), fieldName, null));
            }

            configuration(builder);
            _fields.Add(builder.Build());
            return this;
        }

        public ContentPartDefinitionBuilder WithField<TField>(string fieldName, Action<ContentPartFieldDefinitionBuilder>? configuration = null) where TField : ContentField
            => WithField(fieldName, f =>
            {
                f.OfType<TField>();
                configuration?.Invoke(f);
            });

        public ContentPartDefinition Build()
        {
            if (string.IsNullOrWhiteSpace(_name))
                throw new InvalidOperationException("部件必须有名字。");

            return new ContentPartDefinition(_name, _fields, _settings);
        }
    }

    public class ContentPartFieldDefinitionBuilder
    {
        private readonly string _name;
        private ContentFieldDefinition _fieldDefinition;
        private readonly JsonObject _settings;

        public ContentPartFieldDefinitionBuilder(ContentPartFieldDefinition field)
        {
            _name = field.Name;
            _fieldDefinition = field.FieldDefinition;
            _settings = (JsonObject)field.Settings.DeepClone();
        }

        public string Name => _name;
        public string FieldType => _fieldDefinition.Name;

        public ContentPartFieldDefinitionBuilder OfType(string fieldType)
        {
            _fieldDefinition = new ContentFieldDefinition(fieldType);
            return this;
        }

        public ContentPartFieldDefinitionBuilder OfType<TField>() where TField : ContentField
            => OfType(typeof(TField).Name);

        public ContentPartFieldDefinitionBuilder WithSettings<T>(T settings) where T : class
        {
            _settings[typeof(T).Name] = ContentJson.ToJsonObject(settings, typeof(T));
            return this;
        }

        public ContentPartFieldDefinitionBuilder MergeSettings<T>(Action<T> setting) where T : class, new()
        {
            var current = ContentJson.ToObject<T>(_settings[typeof(T).Name]) ?? new T();
            setting(current);
            return WithSettings(current);
        }

        /// <summary>按设置类名逐个替换（管理界面整体提交一组设置时用）。</summary>
        public ContentPartFieldDefinitionBuilder WithSettings(JsonObject settings)
        {
            foreach (var pair in settings.ToList())
                _settings[pair.Key] = pair.Value?.DeepClone();
            return this;
        }

        public ContentPartFieldDefinitionBuilder WithDisplayName(string? displayName) => MergeSettings<ContentPartFieldSettings>(s => s.DisplayName = displayName);
        public ContentPartFieldDefinitionBuilder WithDescription(string? description) => MergeSettings<ContentPartFieldSettings>(s => s.Description = description);
        public ContentPartFieldDefinitionBuilder WithPosition(string? position) => MergeSettings<ContentPartFieldSettings>(s => s.Position = position);
        public ContentPartFieldDefinitionBuilder Required(bool required = true) => MergeSettings<ContentPartFieldSettings>(s => s.Required = required);
        public ContentPartFieldDefinitionBuilder Filterable(bool filterable = true) => MergeSettings<ContentPartFieldSettings>(s => s.Filterable = filterable);
        public ContentPartFieldDefinitionBuilder WithHint(string? hint) => MergeSettings<ContentPartFieldSettings>(s => s.Hint = hint);
        public ContentPartFieldDefinitionBuilder WithDefaultValue(string? defaultValue) => MergeSettings<ContentPartFieldSettings>(s => s.DefaultValue = defaultValue);

        public ContentPartFieldDefinition Build()
        {
            if (string.IsNullOrWhiteSpace(_fieldDefinition.Name))
                throw new InvalidOperationException($"字段 [{_name}] 没有指定字段类型（OfType）。");

            return new ContentPartFieldDefinition(_fieldDefinition, _name, _settings);
        }
    }
}

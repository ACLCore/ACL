using System.Text.Json.Nodes;

namespace ACLPlugins.Content.Metadata
{
    /// <summary>所有定义的公共部分：名字 + 按设置类型名分桶的 JSON 设置。</summary>
    public abstract class ContentDefinition
    {
        protected ContentDefinition(string name, JsonObject? settings)
        {
            Name = name;
            Settings = settings ?? new JsonObject();
        }

        public string Name { get; }

        /// <summary>键 = 设置类名（如 "ContentTypeSettings"），值 = 该设置对象。</summary>
        public JsonObject Settings { get; }

        public T GetSettings<T>() where T : new()
        {
            var node = Settings[typeof(T).Name];
            return node == null ? new T() : (ContentJson.ToObject<T>(node) ?? new T());
        }

        /// <summary>按设置类名把一段 JSON 放进 Settings（替换）。</summary>
        internal void PutSettings<T>(T value) where T : class
            => Settings[typeof(T).Name] = ContentJson.ToJsonObject(value, typeof(T));
    }

    /// <summary>内容类型 = 名字 + 有序的部件挂接列表。</summary>
    public class ContentTypeDefinition : ContentDefinition
    {
        public ContentTypeDefinition(string name, string? displayName, IEnumerable<ContentTypePartDefinition>? parts, JsonObject? settings)
            : base(name, settings)
        {
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? name : displayName;
            Parts = (parts ?? Array.Empty<ContentTypePartDefinition>()).ToList();
            foreach (var part in Parts)
                part.ContentTypeDefinition = this;
        }

        public ContentTypeDefinition(string name, string? displayName)
            : this(name, displayName, null, null)
        {
        }

        public string DisplayName { get; }

        public IReadOnlyList<ContentTypePartDefinition> Parts { get; }

        /// <summary>存储里的模型 Id（模型索引表按它命名）；未保存过为 null。</summary>
        public long? Id { get; init; }
    }

    /// <summary>部件挂到类型上的一次挂接：挂接名（可与部件名不同，Reusable 部件多挂时靠它区分）+ 部件定义 + 挂接设置。</summary>
    public class ContentTypePartDefinition : ContentDefinition
    {
        public ContentTypePartDefinition(string name, ContentPartDefinition partDefinition, JsonObject? settings)
            : base(name, settings)
        {
            PartDefinition = partDefinition ?? throw new ArgumentNullException(nameof(partDefinition));
        }

        public ContentPartDefinition PartDefinition { get; }

        public ContentTypeDefinition ContentTypeDefinition { get; internal set; } = default!;
    }

    /// <summary>部件定义 = 名字 + 字段挂接列表。有代码类的部件，名字就是类名。</summary>
    public class ContentPartDefinition : ContentDefinition
    {
        public ContentPartDefinition(string name, IEnumerable<ContentPartFieldDefinition>? fields, JsonObject? settings)
            : base(name, settings)
        {
            Fields = (fields ?? Array.Empty<ContentPartFieldDefinition>()).ToList();
            foreach (var field in Fields)
                field.PartDefinition = this;
        }

        public ContentPartDefinition(string name) : this(name, null, null)
        {
        }

        public IReadOnlyList<ContentPartFieldDefinition> Fields { get; }
    }

    /// <summary>字段挂到部件上的一次挂接：字段名 + 字段类型 + 挂接设置。</summary>
    public class ContentPartFieldDefinition : ContentDefinition
    {
        public ContentPartFieldDefinition(ContentFieldDefinition fieldDefinition, string name, JsonObject? settings)
            : base(name, settings)
        {
            FieldDefinition = fieldDefinition ?? throw new ArgumentNullException(nameof(fieldDefinition));
        }

        public ContentFieldDefinition FieldDefinition { get; }

        /// <summary>存储里的字段 Id（SYS_CONTENT_FIELD.Id，值索引的 FieldId）；定义保存并重新加载后才有。</summary>
        public long? Id { get; init; }

        public ContentPartDefinition PartDefinition { get; internal set; } = default!;
    }

    /// <summary>字段类型，名字 = 字段类名（TextField、NumericField…）。</summary>
    public class ContentFieldDefinition
    {
        public ContentFieldDefinition(string name)
        {
            Name = name;
        }

        public string Name { get; }
    }
}

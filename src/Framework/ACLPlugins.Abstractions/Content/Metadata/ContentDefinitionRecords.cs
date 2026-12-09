using System.Text.Json.Nodes;

namespace ACLPlugins.Content.Metadata.Records
{
    /// <summary>整份内容定义：一个 JSON 文档存所有类型与部件。</summary>
    public class ContentDefinitionRecord
    {
        public List<ContentTypeDefinitionRecord> ContentTypeDefinitionRecords { get; set; } = new();
        public List<ContentPartDefinitionRecord> ContentPartDefinitionRecords { get; set; } = new();
    }

    public class ContentTypeDefinitionRecord
    {
        /// <summary>存储里的模型 Id（SYS_CONTENT_TYPE.Id，模型索引表的表名）；未保存过为 null。</summary>
        public long? Id { get; set; }

        public string Name { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        public JsonObject? Settings { get; set; }
        public List<ContentTypePartDefinitionRecord> ContentTypePartDefinitionRecords { get; set; } = new();
    }

    public class ContentTypePartDefinitionRecord
    {
        /// <summary>部件定义名。</summary>
        public string PartName { get; set; } = string.Empty;

        /// <summary>挂接名；不填时等于 PartName。</summary>
        public string Name { get; set; } = string.Empty;

        public JsonObject? Settings { get; set; }
    }

    public class ContentPartDefinitionRecord
    {
        public string Name { get; set; } = string.Empty;
        public JsonObject? Settings { get; set; }
        public List<ContentPartFieldDefinitionRecord> ContentPartFieldDefinitionRecords { get; set; } = new();
    }

    public class ContentPartFieldDefinitionRecord
    {
        /// <summary>存储里的字段 Id（SYS_CONTENT_FIELD.Id，值索引的 FieldId）；未保存过为 null。</summary>
        public long? Id { get; set; }

        /// <summary>字段类型名。</summary>
        public string FieldName { get; set; } = string.Empty;

        /// <summary>字段挂接名。</summary>
        public string Name { get; set; } = string.Empty;

        public JsonObject? Settings { get; set; }
    }
}

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ACLPlugins.Content
{
    /// <summary>可以回到所属内容项的对象（内容项本身、部件、字段）。</summary>
    public interface IContent
    {
        ContentItem ContentItem { get; }
    }

    /// <summary>
    /// 内容元素：一段 JSON（<see cref="Data"/>）上的类型化视图。
    /// 子元素（部件里的字段、内容项里的部件）就是 <see cref="Data"/> 里的同名键，按需实例化并缓存在 <see cref="Elements"/>。
    /// </summary>
    public class ContentElement : IContent
    {
        private Dictionary<string, ContentElement>? _elements;

        protected ContentElement() : this(new JsonObject())
        {
        }

        protected ContentElement(JsonObject data)
        {
            Data = data ?? new JsonObject();
        }

        /// <summary>已实例化的子元素缓存，键是子元素名。框架内部使用。</summary>
        [JsonIgnore]
        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public Dictionary<string, ContentElement> Elements => _elements ??= new Dictionary<string, ContentElement>(StringComparer.Ordinal);

        /// <summary>底层 JSON。类型化属性只是它的一个投影，保存前通过 Apply 写回。</summary>
        [JsonIgnore]
        public JsonObject Data { get; set; }

        /// <summary>所属内容项。内容项自己返回自己。</summary>
        [JsonIgnore]
        public ContentItem ContentItem { get; set; } = default!;

        /// <summary>是否已经实例化过某个子元素（供 Apply 遍历用）。</summary>
        [JsonIgnore]
        public bool HasElements => _elements != null && _elements.Count > 0;
    }

    /// <summary>部件：一组属于同一业务关注点的属性与字段，挂在内容项上。空标记类，JSON 容器本身才是本体。</summary>
    public class ContentPart : ContentElement
    {
        public ContentPart()
        {
        }
    }

    /// <summary>字段：管理员可以挂到部件上的最小可编辑单元。空标记类，具体字段类型决定存什么。</summary>
    public class ContentField : ContentElement
    {
        public ContentField()
        {
        }
    }
}

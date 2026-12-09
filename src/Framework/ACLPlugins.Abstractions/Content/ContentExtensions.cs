using System.Text.Json.Nodes;

namespace ACLPlugins.Content
{
    /// <summary>
    /// 在 JSON 与类型化视图之间来回：Get 读出、Weld 焊入、Apply 写回、Alter 改后写回。
    /// </summary>
    public static class ContentExtensions
    {
        /// <summary>按名字读出子元素；JSON 里没有这个键时返回 null。</summary>
        public static TElement? Get<TElement>(this ContentElement contentElement, string name) where TElement : ContentElement
            => (TElement?)contentElement.Get(typeof(TElement), name);

        /// <summary>按类型名读出部件（部件挂接名 = 类型名的常见情况）。</summary>
        public static TElement? As<TElement>(this ContentElement contentElement) where TElement : ContentElement
            => contentElement.Get<TElement>(typeof(TElement).Name);

        public static ContentElement? Get(this ContentElement contentElement, Type contentElementType, string name)
        {
            ArgumentNullException.ThrowIfNull(contentElement);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            if (contentElement.Elements.TryGetValue(name, out var cached))
            {
                if (contentElementType.IsInstanceOfType(cached))
                    return cached;

                // 之前按裸 ContentPart 读过，现在要更具体的类型：重新实例化并换掉缓存
                contentElement.Elements.Remove(name);
            }

            if (contentElement.Data[name] is not JsonObject elementData)
                return null;

            var result = (ContentElement?)ContentJson.ToObject(elementData, contentElementType)
                         ?? (ContentElement)Activator.CreateInstance(contentElementType)!;
            result.Data = elementData;
            result.ContentItem = contentElement.ContentItem;
            contentElement.Elements[name] = result;
            return result;
        }

        /// <summary>读出子元素；不存在时创建一个空的并焊入。</summary>
        public static TElement GetOrCreate<TElement>(this ContentElement contentElement, string name) where TElement : ContentElement, new()
        {
            var existing = contentElement.Get<TElement>(name);
            if (existing != null) return existing;

            var element = new TElement();
            contentElement.Weld(name, element);
            return element;
        }

        public static ContentElement GetOrCreate(this ContentElement contentElement, Type contentElementType, string name)
        {
            var existing = contentElement.Get(contentElementType, name);
            if (existing != null) return existing;

            var element = (ContentElement)Activator.CreateInstance(contentElementType)!;
            contentElement.Weld(name, element);
            return element;
        }

        /// <summary>
        /// 把一个新元素焊到指定名字下：类型化属性序列化成 JSON 写入 Data[name]，元素自己的 Data 指向这段 JSON。
        /// 已存在同名键时不覆盖，直接返回。
        /// </summary>
        public static ContentElement Weld(this ContentElement contentElement, string name, ContentElement element)
        {
            ArgumentNullException.ThrowIfNull(contentElement);
            ArgumentNullException.ThrowIfNull(element);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            if (contentElement.Data.ContainsKey(name))
                return contentElement;

            var json = ContentJson.ToJsonObject(element, element.GetType());
            contentElement.Data[name] = json;
            element.Data = json;
            element.ContentItem = contentElement.ContentItem;
            contentElement.Elements[name] = element;
            return contentElement;
        }

        /// <summary>按类型名焊入部件。</summary>
        public static ContentElement Weld<TElement>(this ContentElement contentElement, TElement element) where TElement : ContentElement
            => contentElement.Weld(typeof(TElement).Name, element);

        /// <summary>
        /// 把元素的类型化属性合并回 Data[name]。未知键保留，所以代码部件里管理员后加的字段不会被冲掉。
        /// </summary>
        public static ContentElement Apply(this ContentElement contentElement, string name, ContentElement element)
        {
            ArgumentNullException.ThrowIfNull(contentElement);
            ArgumentNullException.ThrowIfNull(element);

            var incoming = ContentJson.ToJsonObject(element, element.GetType());

            if (contentElement.Data[name] is JsonObject existing)
            {
                ContentJson.Merge(existing, incoming);
                element.Data = existing;
            }
            else
            {
                contentElement.Data[name] = incoming;
                element.Data = incoming;
            }

            element.ContentItem = contentElement.ContentItem;
            contentElement.Elements[name] = element;
            return contentElement;
        }

        public static ContentElement Apply<TElement>(this ContentElement contentElement, TElement element) where TElement : ContentElement
            => contentElement.Apply(typeof(TElement).Name, element);

        /// <summary>把元素自己的类型化属性写回它所在的 JSON 节点（不换父节点）。</summary>
        public static void Apply(this ContentElement element)
        {
            ArgumentNullException.ThrowIfNull(element);
            var incoming = ContentJson.ToJsonObject(element, element.GetType());
            ContentJson.Merge(element.Data, incoming);
        }

        /// <summary>递归把所有已实例化的子元素写回 JSON。保存前调用一次即可。</summary>
        public static void ApplyAll(this ContentElement contentElement)
        {
            ArgumentNullException.ThrowIfNull(contentElement);
            if (!contentElement.HasElements) return;

            foreach (var pair in contentElement.Elements.ToList())
            {
                pair.Value.ApplyAll();
                contentElement.Apply(pair.Key, pair.Value);
            }
        }

        /// <summary>读出（没有就创建）、修改、写回，一步完成。</summary>
        public static ContentElement Alter<TElement>(this ContentElement contentElement, string name, Action<TElement> action) where TElement : ContentElement, new()
        {
            var element = contentElement.GetOrCreate<TElement>(name);
            action(element);
            contentElement.Apply(name, element);
            return contentElement;
        }

        public static ContentElement Alter<TElement>(this ContentElement contentElement, Action<TElement> action) where TElement : ContentElement, new()
            => contentElement.Alter(typeof(TElement).Name, action);

        /// <summary>内容项里是否已有某个部件 / 元素。</summary>
        public static bool Has(this ContentElement contentElement, string name)
            => contentElement.Data[name] is JsonObject;

        public static bool Has<TElement>(this ContentElement contentElement) where TElement : ContentElement
            => contentElement.Has(typeof(TElement).Name);

        /// <summary>移除一个子元素及其 JSON。</summary>
        public static ContentElement Remove(this ContentElement contentElement, string name)
        {
            contentElement.Data.Remove(name);
            contentElement.Elements.Remove(name);
            return contentElement;
        }
    }
}

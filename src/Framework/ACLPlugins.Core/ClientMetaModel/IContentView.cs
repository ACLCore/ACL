namespace ACLPlugins.UI.Definition.ClientMetaModel
{
    /// <summary>
    /// 内容视图（单据、卡片、审核页、嵌入部件）的统一标记契约接口。
    /// 用于在编译期约束 Part&lt;TView&gt; 等场景只能嵌入内容视图。
    /// </summary>
    public interface IContentView
    {
    }

    /// <summary>
    /// 泛型内容视图契约接口，明确绑定特定实体模型。
    /// 用于在编译期约束 EditWith&lt;TContentView&gt; 只能传入相同实体的 ContentView。
    /// </summary>
    public interface IContentView<TModel> : IContentView
    {
    }
}

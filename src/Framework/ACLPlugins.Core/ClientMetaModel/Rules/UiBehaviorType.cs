namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>条件成立时触发的 UI 行为。</summary>
    public enum UiBehaviorType
    {
        Visible = 0,
        Readonly = 1,
        Required = 2,
        Disabled = 3,
        Alert = 4,
        Style = 5
    }
}

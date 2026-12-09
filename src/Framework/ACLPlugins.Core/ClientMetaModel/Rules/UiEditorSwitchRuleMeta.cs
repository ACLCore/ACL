namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 按条件切换字段编辑器（EditorType）。
    /// 规则按声明顺序匹配，首条命中生效。
    /// </summary>
    public class UiEditorSwitchRuleMeta
    {
        public UiConditionRule Condition { get; set; } = new();

        public string EditorType { get; set; } = string.Empty;



        public UiEditorSwitchRuleMeta Clone()
        {
            return new UiEditorSwitchRuleMeta
            {
                Condition = Condition.Clone(),
                EditorType = EditorType
            };
        }
    }
}

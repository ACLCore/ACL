namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 规则求值触发时机（类比 UpdateSourceTrigger）。
    /// </summary>
    public enum UiRuleEvaluateTrigger
    {
        /// <summary>字段值变更时立即求值（默认）。</summary>
        OnChange = 0,

        /// <summary>控件失焦时求值。</summary>
        OnBlur = 1,

        /// <summary>仅保存/提交时求值（多用于校验）。</summary>
        OnSave = 2
    }
}

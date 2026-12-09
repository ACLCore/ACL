namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 字段校验规则元数据。可与 <see cref="UiConditionRule"/> 组合实现条件校验。
    /// </summary>
    public class UiValidationRuleMeta
    {
        public UiValidationKind Kind { get; set; }

        /// <summary>条件成立时才执行此校验；为空表示始终执行。</summary>
        public UiConditionRule? When { get; set; }

        public string? Pattern { get; set; }

        public object? Min { get; set; }

        public object? Max { get; set; }

        public string Message { get; set; } = string.Empty;

        public UiRuleEvaluateTrigger EvaluateOn { get; set; } = UiRuleEvaluateTrigger.OnChange;

        public UiValidationRuleMeta Clone()
        {
            return new UiValidationRuleMeta
            {
                Kind = Kind,
                When = When?.Clone(),
                Pattern = Pattern,
                Min = Min,
                Max = Max,
                Message = Message,
                EvaluateOn = EvaluateOn
            };
        }
    }
}

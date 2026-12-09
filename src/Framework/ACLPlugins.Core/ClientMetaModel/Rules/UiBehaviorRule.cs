namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 动态 UI 规则：当 <see cref="Condition"/> 为真时触发 <see cref="Behavior"/>。
    /// </summary>
    public class UiBehaviorRule
    {
        public UiBehaviorType Behavior { get; set; }

        public UiConditionRule Condition { get; set; } = new();

        /// <summary>Alert 文案。</summary>
        public string? Message { get; set; }

        /// <summary>Style 行为载荷。</summary>
        public UiStylePayload? Style { get; set; }

        public UiRuleEvaluateTrigger EvaluateOn { get; set; } = UiRuleEvaluateTrigger.OnChange;

        public UiBehaviorRule Clone()
        {
            return new UiBehaviorRule
            {
                Behavior = Behavior,
                Condition = Condition.Clone(),
                Message = Message,
                Style = Style?.Clone(),
                EvaluateOn = EvaluateOn
            };
        }
    }
}

namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 列表行条件样式。首条条件命中生效。
    /// </summary>
    public class RowStyleRuleMeta
    {
        public UiConditionRule Condition { get; set; } = new();

        public UiStylePayload Style { get; set; } = new();

        /// <summary>旧版字符串表达式（仅兼容读取；新代码请用 Lambda  overload）。</summary>
        [Obsolete("请改用 ViewBuilder.AddRowStyleRule(Expression<Func<T,bool>>, ...)。", false)]
        public string? LegacyExpression { get; set; }

        public RowStyleRuleMeta Clone()
        {
            return new RowStyleRuleMeta
            {
                Condition = Condition.Clone(),
                Style = Style.Clone(),
                LegacyExpression = LegacyExpression
            };
        }
    }
}

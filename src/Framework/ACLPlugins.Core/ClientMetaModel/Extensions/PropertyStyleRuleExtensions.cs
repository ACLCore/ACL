using System;
using System.Linq.Expressions;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Extensions
{
    /// <summary>
    /// 字段条件样式 Fluent API。
    /// </summary>
    public static class PropertyStyleRuleExtensions
    {
        public static PropertyBuilder<TEntity, TProperty> StyleWhen<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            Expression<Func<TEntity, bool>> predicate,
            string? cssClass = null,
            string? inlineStyle = null,
            string? maxWidth = null,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(predicate);

            builder.Meta.DynamicRules.Add(new UiBehaviorRule
            {
                Behavior = UiBehaviorType.Style,
                Condition = RuleExpressionParser.Parse(predicate),
                EvaluateOn = evaluateOn,
                Style = new UiStylePayload
                {
                    CssClass = cssClass,
                    InlineStyle = inlineStyle,
                    MaxWidth = maxWidth
                }
            });
            return builder;
        }
    }
}

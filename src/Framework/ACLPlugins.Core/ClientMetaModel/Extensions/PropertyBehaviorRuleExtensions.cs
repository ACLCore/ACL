using System;
using System.Linq.Expressions;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Extensions
{
    /// <summary>
    /// 字段动态行为 Fluent API：Visible / Readonly / Required / Disabled / Alert。
    /// </summary>
    public static class PropertyBehaviorRuleExtensions
    {
        public static PropertyBuilder<TEntity, TProperty> AddBehaviorRule<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            UiBehaviorType behavior,
            Expression<Func<TEntity, bool>> predicate,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange,
            string? message = null,
            UiStylePayload? style = null)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(predicate);

            builder.Meta.DynamicRules.Add(new UiBehaviorRule
            {
                Behavior = behavior,
                Condition = RuleExpressionParser.Parse(predicate),
                EvaluateOn = evaluateOn,
                Message = message,
                Style = style
            });
            return builder;
        }

        public static PropertyBuilder<TEntity, TProperty> Visible<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            Expression<Func<TEntity, bool>> predicate,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
            => builder.AddBehaviorRule(UiBehaviorType.Visible, predicate, evaluateOn);

        public static PropertyBuilder<TEntity, TProperty> Hidden<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            Expression<Func<TEntity, bool>> predicate)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(predicate);

            builder.Meta.DynamicRules.Add(new UiBehaviorRule
            {
                Behavior = UiBehaviorType.Visible,
                Condition = new UiConditionRule
                {
                    Logic = "NOT",
                    Children = [RuleExpressionParser.Parse(predicate)]
                }
            });
            return builder;
        }

        public static PropertyBuilder<TEntity, TProperty> Hidden<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            bool isHidden = true)
        {
            ArgumentNullException.ThrowIfNull(builder);
            if (!isHidden) return builder;

            builder.Meta.DynamicRules.Add(new UiBehaviorRule
            {
                Behavior = UiBehaviorType.Visible,
                Condition = new UiConditionRule { Logic = "CONST", Value = false }
            });
            return builder;
        }

        public static PropertyBuilder<TEntity, TProperty> Readonly<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            Expression<Func<TEntity, bool>> predicate,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
            => builder.AddBehaviorRule(UiBehaviorType.Readonly, predicate, evaluateOn);

        public static PropertyBuilder<TEntity, TProperty> Required<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            Expression<Func<TEntity, bool>> predicate,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
            => builder.AddBehaviorRule(UiBehaviorType.Required, predicate, evaluateOn);

        public static PropertyBuilder<TEntity, TProperty> Disabled<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            Expression<Func<TEntity, bool>> predicate,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
            => builder.AddBehaviorRule(UiBehaviorType.Disabled, predicate, evaluateOn);

        public static PropertyBuilder<TEntity, TProperty> Alert<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            Expression<Func<TEntity, bool>> predicate,
            string message,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
        {
            if (string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("告警文案不能为空。", nameof(message));

            return builder.AddBehaviorRule(UiBehaviorType.Alert, predicate, evaluateOn, message);
        }
    }
}

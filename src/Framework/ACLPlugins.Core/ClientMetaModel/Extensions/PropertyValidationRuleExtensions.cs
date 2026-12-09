using System;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Extensions
{
    /// <summary>
    /// 字段校验规则 Fluent API（元数据驱动，前后端可共用声明）。
    /// </summary>
    public static class PropertyValidationRuleExtensions
    {
        public static PropertyBuilder<TEntity, TProperty> ValidateRegex<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            string pattern,
            string message,
            Expression<Func<TEntity, bool>>? when = null,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
        {
            ArgumentNullException.ThrowIfNull(builder);
            if (string.IsNullOrWhiteSpace(pattern))
                throw new ArgumentException("正则表达式不能为空。", nameof(pattern));
            if (string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("校验消息不能为空。", nameof(message));

            _ = new Regex(pattern);

            builder.Meta.ValidationRules.Add(new UiValidationRuleMeta
            {
                Kind = UiValidationKind.Regex,
                Pattern = pattern,
                Message = message,
                When = when == null ? null : RuleExpressionParser.Parse(when),
                EvaluateOn = evaluateOn
            });
            return builder;
        }

        public static PropertyBuilder<TEntity, TProperty> ValidateRange<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            object? min,
            object? max,
            string message,
            Expression<Func<TEntity, bool>>? when = null,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
        {
            ArgumentNullException.ThrowIfNull(builder);
            if (string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("校验消息不能为空。", nameof(message));

            builder.Meta.ValidationRules.Add(new UiValidationRuleMeta
            {
                Kind = UiValidationKind.Range,
                Min = min,
                Max = max,
                Message = message,
                When = when == null ? null : RuleExpressionParser.Parse(when),
                EvaluateOn = evaluateOn
            });
            return builder;
        }

        public static PropertyBuilder<TEntity, TProperty> ValidateMinLength<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            int minLength,
            string message,
            Expression<Func<TEntity, bool>>? when = null,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.Meta.ValidationRules.Add(new UiValidationRuleMeta
            {
                Kind = UiValidationKind.MinLength,
                Min = minLength,
                Message = message,
                When = when == null ? null : RuleExpressionParser.Parse(when),
                EvaluateOn = evaluateOn
            });
            return builder;
        }

        public static PropertyBuilder<TEntity, TProperty> ValidateMaxLength<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            int maxLength,
            string message,
            Expression<Func<TEntity, bool>>? when = null,
            UiRuleEvaluateTrigger evaluateOn = UiRuleEvaluateTrigger.OnChange)
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.Meta.ValidationRules.Add(new UiValidationRuleMeta
            {
                Kind = UiValidationKind.MaxLength,
                Max = maxLength,
                Message = message,
                When = when == null ? null : RuleExpressionParser.Parse(when),
                EvaluateOn = evaluateOn
            });
            return builder;
        }
    }
}

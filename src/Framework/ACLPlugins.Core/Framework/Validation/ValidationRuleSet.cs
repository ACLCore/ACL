using System;
using System.Collections.Generic;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 校验规则集合，提供友好的 Fluent API 供用户注册规则
    /// </summary>
    public class ValidationRuleSet
    {
        private readonly List<IValidationRule> _rules = new List<IValidationRule>();

        public IReadOnlyList<IValidationRule> Rules => _rules;

        /// <summary>
        /// 添加非空必填规则
        /// </summary>
        public ValidationRuleSet AddRequired(IManagedProperty property, string customMessage = null)
        {
            _rules.Add(new RequiredRule(property, customMessage));
            return this;
        }

        /// <summary>
        /// 添加正则匹配规则
        /// </summary>
        public ValidationRuleSet AddRegex(IManagedProperty property, string pattern, string customMessage = null)
        {
            _rules.Add(new RegexMatchRule(property, pattern, customMessage));
            return this;
        }

        /// <summary>
        /// 添加自定义逻辑钩子规则
        /// </summary>
        public ValidationRuleSet AddCustom(Action<ManagedEntity, ValidationContext> handler)
        {
            _rules.Add(new HandlerRule(handler));
            return this;
        }

        /// <summary>
        /// 直接添加自定义实现 IValidationRule 的规则类
        /// </summary>
        public ValidationRuleSet AddRule(IValidationRule rule)
        {
            if (rule != null)
            {
                _rules.Add(rule);
            }
            return this;
        }

        /// <summary>
        /// 对指定实体评估所有注册的规则
        /// </summary>
        public ValidationResult Validate(ManagedEntity entity)
        {
            var context = new ValidationContext();
            foreach (var rule in _rules)
            {
                rule.Validate(entity, context);
            }
            return new ValidationResult(context.BrokenRules, context.FieldErrors);
        }
    }
}

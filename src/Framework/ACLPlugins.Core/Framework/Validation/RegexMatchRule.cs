using System;
using System.Text.RegularExpressions;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 正则表达式匹配校验规则
    /// </summary>
    public class RegexMatchRule : IValidationRule
    {
        public IManagedProperty Property { get; }
        public Regex Regex { get; }
        public string CustomMessage { get; }
        public string? DisplayName { get; }

        public RegexMatchRule(IManagedProperty property, string pattern, string customMessage = null, string? displayName = null)
        {
            Property = property ?? throw new ArgumentNullException(nameof(property));
            if (string.IsNullOrWhiteSpace(pattern)) throw new ArgumentNullException(nameof(pattern));
            Regex = new Regex(pattern);
            CustomMessage = customMessage;
            DisplayName = displayName;
        }

        public void Validate(ManagedEntity entity, ValidationContext context)
        {
            var value = entity.GetPropertyValue(Property);
            if (value == null) return; // 空值交给 RequiredRule 处理

            string strValue = value.ToString();
            if (string.IsNullOrEmpty(strValue) || Regex.IsMatch(strValue)) return;

            var template = string.IsNullOrEmpty(CustomMessage) ? ValidationMessages.Format : CustomMessage;
            context.AddBrokenRule(Property.Name,
                ValidationMessages.Text(entity?.GetType().Assembly, template, string.IsNullOrEmpty(DisplayName) ? Property.Name : DisplayName));
        }
    }
}

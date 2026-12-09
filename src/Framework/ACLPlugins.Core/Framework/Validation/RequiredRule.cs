using System;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 非空/必填校验规则
    /// </summary>
    public class RequiredRule : IValidationRule
    {
        public IManagedProperty Property { get; }
        public string CustomMessage { get; }
        public string? DisplayName { get; }

        public RequiredRule(IManagedProperty property, string customMessage = null, string? displayName = null)
        {
            Property = property ?? throw new ArgumentNullException(nameof(property));
            CustomMessage = customMessage;
            DisplayName = displayName;
        }

        public void Validate(ManagedEntity entity, ValidationContext context)
        {
            var value = entity.GetPropertyValue(Property);
            if (value != null && !(value is string str && string.IsNullOrWhiteSpace(str))) return;

            var template = string.IsNullOrEmpty(CustomMessage) ? ValidationMessages.Required : CustomMessage;
            context.AddBrokenRule(Property.Name,
                ValidationMessages.Text(entity?.GetType().Assembly, template, DisplayName ?? Property.Name));
        }
    }
}

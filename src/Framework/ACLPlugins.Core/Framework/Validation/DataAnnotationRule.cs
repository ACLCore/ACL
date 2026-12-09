using System;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 通用 DataAnnotations 特性校验规则，承接 [MaxLength] / [StringLength] / [Range] / 自定义特性等。
    /// [Required] 与 [RegularExpression] 另有专门规则，提示文字统一来自 <see cref="ValidationMessages"/>。
    /// </summary>
    public class DataAnnotationRule : IValidationRule
    {
        private readonly System.ComponentModel.DataAnnotations.ValidationAttribute _attribute;

        public IManagedProperty Property { get; }

        public string DisplayName { get; }

        public DataAnnotationRule(
            IManagedProperty property,
            System.ComponentModel.DataAnnotations.ValidationAttribute attribute,
            string displayName = null)
        {
            Property = property ?? throw new ArgumentNullException(nameof(property));
            _attribute = attribute ?? throw new ArgumentNullException(nameof(attribute));
            DisplayName = string.IsNullOrEmpty(displayName) ? property.Name : displayName;
        }

        public void Validate(ManagedEntity entity, ValidationContext context)
        {
            if (entity == null) return;

            var value = entity.GetPropertyValue(Property);
            var attributeContext = new System.ComponentModel.DataAnnotations.ValidationContext(entity)
            {
                MemberName = Property.Name,
                DisplayName = DisplayName
            };

            var result = _attribute.GetValidationResult(value, attributeContext);
            if (result == System.ComponentModel.DataAnnotations.ValidationResult.Success) return;

            context.AddBrokenRule(Property.Name, ValidationMessages.For(entity.GetType().Assembly, _attribute, DisplayName, result?.ErrorMessage));
        }
    }
}

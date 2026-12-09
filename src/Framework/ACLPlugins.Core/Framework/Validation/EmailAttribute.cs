using System;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 标记该字符串属性按电子邮箱格式校验。空值视为未填写，不报错。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class EmailAttribute : ValidationAttribute
    {
        public const string Pattern = @"^[^@\s]+@[^@\s]+\.[^@\s]+$";
        public const string OptionalPattern = @"^(?:[^@\s]+@[^@\s]+\.[^@\s]+)?$";

        public EmailAttribute()
        {
            ErrorMessage = ValidationMessages.Format;
        }

        public override bool IsValid(object? value)
        {
            if (value is null) return true;
            var text = Convert.ToString(value);
            if (string.IsNullOrWhiteSpace(text)) return true;
            return Regex.IsMatch(text.Trim(), Pattern, RegexOptions.CultureInvariant);
        }
    }
}

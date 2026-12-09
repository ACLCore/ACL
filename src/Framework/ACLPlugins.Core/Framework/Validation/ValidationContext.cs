using System.Collections.Generic;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 校验上下文，用于收集校验过程中的错误消息
    /// </summary>
    public class ValidationContext
    {
        /// <summary>
        /// 不属于任何字段的实体级错误，在 <see cref="FieldErrors"/> 中使用的键
        /// </summary>
        public const string EntityLevelKey = "";

        /// <summary>
        /// 扁平化的错误文本，格式为 "字段名:消息"
        /// </summary>
        public List<string> BrokenRules { get; } = new List<string>();

        /// <summary>
        /// 按字段分组的错误消息，供前端定位到具体控件
        /// </summary>
        public Dictionary<string, List<string>> FieldErrors { get; } = new Dictionary<string, List<string>>();

        public void AddBrokenRule(string propertyName, string message)
        {
            BrokenRules.Add($"{propertyName}:{message}");
            AddFieldError(propertyName, message);
        }

        public void AddBrokenRule(string message)
        {
            BrokenRules.Add(message);
            AddFieldError(EntityLevelKey, message);
        }

        private void AddFieldError(string field, string message)
        {
            var key = field ?? EntityLevelKey;
            if (!FieldErrors.TryGetValue(key, out var messages))
            {
                messages = new List<string>();
                FieldErrors[key] = messages;
            }
            messages.Add(message);
        }
    }
}

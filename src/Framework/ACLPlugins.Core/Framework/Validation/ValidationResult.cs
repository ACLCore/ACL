using System.Collections.Generic;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 校验结果封装对象
    /// </summary>
    public class ValidationResult
    {
        public bool IsValid => Errors.Count == 0;

        /// <summary>
        /// 扁平化的错误文本，格式为 "字段名:消息"
        /// </summary>
        public List<string> Errors { get; } = new List<string>();

        /// <summary>
        /// 按字段分组的错误消息，供前端定位到具体控件
        /// </summary>
        public Dictionary<string, List<string>> FieldErrors { get; } = new Dictionary<string, List<string>>();

        public ValidationResult(IEnumerable<string> errors)
            : this(errors, null)
        {
        }

        public ValidationResult(IEnumerable<string> errors, IReadOnlyDictionary<string, List<string>> fieldErrors)
        {
            if (errors != null)
            {
                Errors.AddRange(errors);
            }

            if (fieldErrors != null)
            {
                foreach (var pair in fieldErrors)
                {
                    FieldErrors[pair.Key] = new List<string>(pair.Value);
                }
            }
        }
    }
}

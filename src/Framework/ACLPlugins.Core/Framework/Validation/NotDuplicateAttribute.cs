using System;

namespace ACLPlugins.Core.Framework.Validation
{
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class NotDuplicateAttribute : Attribute
    {
        public string ErrorMessage { get; set; } = "{0}不能重复";

        /// <summary>
        /// 相同 Group 的属性组成联合排重与联合唯一索引；留空则仅该列唯一。
        /// </summary>
        public string? Group { get; set; }
    }
}

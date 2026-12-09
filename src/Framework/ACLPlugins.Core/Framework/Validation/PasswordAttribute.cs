using System;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 标记该字符串属性在新建/复制保存时按明文密码处理：落库前自动哈希。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class PasswordAttribute : Attribute
    {
    }
}

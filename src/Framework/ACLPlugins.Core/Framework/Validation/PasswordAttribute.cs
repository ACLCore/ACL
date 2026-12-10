using System;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 标记该字段在新建/复制保存时按明文密码处理：保存前自动做哈希加密。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class PasswordAttribute : Attribute
    {
    }
}

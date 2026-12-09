using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 标在实体类上：<c>DeleteAsync</c> 物理删行。
    /// 不写则 <c>BaseEntity</c> 仍软删。<c>[Table]</c> 只负责表名。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class HardDeleteAttribute : Attribute
    {
    }
}

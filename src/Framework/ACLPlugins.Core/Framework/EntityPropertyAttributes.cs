using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 声明本表持久化属性，由 Source Generator 自动生成 <c>P&lt;T&gt;.Register</c> 与 <c>GetProperty / SetProperty</c>。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
    public sealed class ManagedPropertyAttribute : Attribute
    {
        /// <summary>默认值（可选）。只能是特性常量；<c>decimal</c> 写成 <c>1.0</c>，由生成器转成属性类型。</summary>
        public object? DefaultValue { get; set; }
    }

    /// <summary>
    /// 声明外键 Id 属性，由 Source Generator 自动生成 <c>P&lt;T&gt;.RegisterRefId</c> 与 <c>GetProperty / SetProperty</c>。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
    public sealed class RefIdAttribute : Attribute
    {
        public ReferenceType ReferenceType { get; }

        public RefIdAttribute(ReferenceType referenceType = ReferenceType.Normal)
        {
            ReferenceType = referenceType;
        }
    }

    /// <summary>
    /// 声明父表外键 Id 属性（等价于 <c>[RefId(ReferenceType.Parent)]</c>），由 Source Generator 自动生成 <c>P&lt;T&gt;.RegisterRefId(..., ReferenceType.Parent)</c>。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
    public sealed class ParentIdAttribute : Attribute
    {
    }

    /// <summary>
    /// 声明跨表引用：标在实体属性上生成 <c>RegisterRef</c> 导航属性（无参默认匹配同名 <c>XxxId</c>），
    /// 标在标量属性上并传多段路径则生成 <c>RegisterRefProperty</c> 跨表路径投影列。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
    public sealed class RefAttribute : Attribute
    {
        /// <summary>对应的外键属性名（单体导航）或跨表路径段（路径投影）。</summary>
        public string[] Path { get; }

        public RefAttribute()
        {
            Path = Array.Empty<string>();
        }

        public RefAttribute(params string[] path)
        {
            Path = path ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// 声明子表集合，由 Source Generator 自动生成注册与 <c>GetLazyList</c>。
    /// 默认是聚合子表（<c>RegisterChildren</c>），保存父实体时按提交内容对账增删改。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
    public sealed class ChildrenAttribute : Attribute
    {
        /// <summary>
        /// <c>false</c> 时注册为只读关联列表（<c>RegisterNavigationList</c>）：页面用 <c>AttachChild</c> 挂页签，保存父实体时不对账。
        /// </summary>
        public bool Aggregate { get; set; } = true;
    }

    /// <summary>
    /// 声明本行只读计算属性，由 Source Generator 自动生成 <c>P&lt;T&gt;.RegisterComputed</c>，免写 <c>[NotMapped]</c>。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
    public sealed class ComputedAttribute : Attribute
    {
    }
}

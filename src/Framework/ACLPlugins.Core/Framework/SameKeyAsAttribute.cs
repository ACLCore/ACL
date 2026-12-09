using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 同主键 1:1 表：主键就是宿主记录的主键（如物料扩展表）。
    /// 页签打开时还没有这一行，第一次保存带着宿主主键按修改提交、按新增写入；
    /// 没标这个特性的实体，修改一条库里没有的记录会报“记录不存在”。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class SameKeyAsAttribute : Attribute
    {
        /// <param name="hostEntity">宿主实体短名，如 <c>MItem</c>；扩展表所在模块不一定引用宿主类型。</param>
        public SameKeyAsAttribute(string hostEntity)
        {
            if (string.IsNullOrWhiteSpace(hostEntity))
                throw new ArgumentException("Host entity name is required.", nameof(hostEntity));
            HostEntity = hostEntity;
        }

        public string HostEntity { get; }

        public static bool IsDeclaredOn(Type entityType)
            => Attribute.IsDefined(entityType, typeof(SameKeyAsAttribute), inherit: true);
    }
}

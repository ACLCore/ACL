using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 标记由扫描维护的目录表（视图、按钮、接口、AI 工具）。
    /// 这些行只由扫描新增、更新和删除，页面上只读。授权页从这些表读名称和权限码，
    /// 如果允许通用接口改写，就能伪造“名称正常、权限码为 *”的行。
    /// 通用的保存、批量保存（含删除）和导入接口一律拒绝这些实体。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class CatalogManagedAttribute : Attribute
    {
        public static bool IsDefinedOn(Type? type)
            => type != null && Attribute.IsDefined(type, typeof(CatalogManagedAttribute), inherit: false);

        public static void ThrowIfManaged(Type? type)
        {
            if (IsDefinedOn(type))
                throw new BusinessValidationException($"{type!.Name} 由模块扫描维护，不能新增、修改、删除或导入。");
        }
    }
}

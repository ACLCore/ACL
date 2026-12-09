using System;
using System.Linq;
using System.Reflection;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACLPlugins.Data.Validation
{
    /// <summary>
    /// 把当前属性上的 <see cref="NotDuplicateAttribute"/> 转成 SqlSugar 唯一索引组名。
    /// 未设 Group → 单列唯一；相同 Group 的列写入同一组名 → 联合唯一索引。
    /// </summary>
    public static class NotDuplicateIndexMapper
    {
        public static string[] GroupsFor(PropertyInfo property)
        {
            if (property == null || IsKey(property)) return Array.Empty<string>();

            var attr = property.GetCustomAttribute<NotDuplicateAttribute>();
            if (attr == null) return Array.Empty<string>();

            var owner = property.DeclaringType?.Name ?? "Entity";
            var suffix = string.IsNullOrWhiteSpace(attr.Group) ? property.Name : attr.Group.Trim();
            return new[] { $"UX_{owner}_{suffix}" };
        }

        private static bool IsKey(PropertyInfo property)
        {
            var attributes = property.GetCustomAttributes(true);
            return attributes.Any(it => it is EntityKeyAttribute)
                || attributes.Any(it => it is System.ComponentModel.DataAnnotations.KeyAttribute)
                || property.Name.Equals("Id", StringComparison.OrdinalIgnoreCase);
        }
    }
}

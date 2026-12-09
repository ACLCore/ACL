using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 通用导出列：优先列表列（OnList），否则 Properties 模板缓存，再否则实体可持久化标量。
/// </summary>
public static class ExportColumnResolver
{
    public static IReadOnlyList<EntityPropertyMeta> Resolve(EntityViewMeta? viewMeta, Type entityType)
    {
        if (viewMeta?.ListProperties is { Count: > 0 })
            return viewMeta.ListProperties;

        if (viewMeta?.Properties is { Count: > 0 })
            return viewMeta.Properties;

        return BuildFromEntity(entityType);
    }

    private static List<EntityPropertyMeta> BuildFromEntity(Type entityType)
    {
        var list = new List<EntityPropertyMeta>();
        foreach (var p in entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!IsScalarPersistable(p))
                continue;

            list.Add(new EntityPropertyMeta
            {
                PropertyName = p.Name,
                Label = p.Name
            });
        }

        return list;
    }

    private static bool IsScalarPersistable(PropertyInfo p)
    {
        if (p.GetCustomAttribute<NotMappedAttribute>() != null)
            return false;
        if (p.GetIndexParameters().Length > 0)
            return false;

        var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
        if (t == typeof(string) || t.IsPrimitive || t.IsEnum)
            return true;
        return t == typeof(decimal) || t == typeof(DateTime) || t == typeof(Guid);
    }
}

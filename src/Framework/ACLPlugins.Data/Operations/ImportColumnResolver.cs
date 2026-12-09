using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 通用导入列：优先 OnImport，否则表单可写标量，再否则实体可持久化标量。
/// </summary>
public static class ImportColumnResolver
{
    public static readonly HashSet<string> ExcludedPropertyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "ETag", "CreatedAt", "CreatedBy", "UpdatedAt", "UpdatedBy", "IsDeleted", "OrgId", "EnterpriseId"
    };

    private static readonly HashSet<string> ExcludedEditors = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password", "Image", "Lookup", "LookupPopup"
    };

    public static bool IsExcludedName(string? propertyName)
        => !string.IsNullOrEmpty(propertyName) && ExcludedPropertyNames.Contains(propertyName);

    /// <summary>
    /// 自动列永远排除的字段。<see cref="ExcludedPropertyNames"/> 里的 OrgId 只在回落列里排除；
    /// 页面 OnImport 写明所属组织时要能进模板。
    /// </summary>
    public static bool IsHardExcluded(string? propertyName)
        => IsExcludedName(propertyName)
           && !string.Equals(propertyName, "OrgId", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<EntityPropertyMeta> Resolve(EntityViewMeta? viewMeta, Type entityType)
    {
        if (viewMeta?.ImportProperties is { Count: > 0 })
        {
            return viewMeta.ImportProperties.Where(p => IsImportable(p, fallbackFilters: false)).ToList();
        }

        if (viewMeta?.DetailProperties is { Count: > 0 })
        {
            return viewMeta.DetailProperties.Where(p => IsImportable(p, fallbackFilters: true)).ToList();
        }

        return BuildFromEntity(entityType);
    }

    private static bool IsImportable(EntityPropertyMeta p, bool fallbackFilters)
    {
        if (string.IsNullOrEmpty(p.PropertyName) || IsHardExcluded(p.PropertyName))
            return false;
        if (!fallbackFilters)
            return true;
        if (IsExcludedName(p.PropertyName))
            return false;
        if (!string.IsNullOrEmpty(p.EditorType) && ExcludedEditors.Contains(p.EditorType))
            return false;
        if (p.IsReadonly || p.IsReadonlyOnInsert)
            return false;
        return true;
    }

    private static List<EntityPropertyMeta> BuildFromEntity(Type entityType)
    {
        var list = new List<EntityPropertyMeta>();
        foreach (var p in entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!IsScalarPersistable(p) || IsExcludedName(p.Name))
                continue;

            list.Add(new EntityPropertyMeta
            {
                PropertyName = p.Name,
                Label = p.Name,
                IsRequired = p.GetCustomAttribute<System.ComponentModel.DataAnnotations.RequiredAttribute>() != null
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

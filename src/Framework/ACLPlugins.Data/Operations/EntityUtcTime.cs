using System.Collections;
using System.Reflection;
using ACLPlugins.Core.Framework;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Data.Operations;

/// <summary>实体查询结果的 UTC DateTime 识别与标记（供列表、导出、子表选择共用，不触发懒加载）。</summary>
public static class EntityUtcTime
{
    public static List<string> GetUtcFields(Type entityType, EntityViewMeta? viewMeta)
    {
        var nonUtc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (viewMeta != null)
        {
            foreach (var col in viewMeta.ListProperties.Concat(viewMeta.DetailProperties))
                if (string.Equals(col.EditorType, "Date", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(col.EditorType, "Time", StringComparison.OrdinalIgnoreCase))
                    nonUtc.Add(col.PropertyName);
        }

        return entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && (p.PropertyType == typeof(DateTime) || p.PropertyType == typeof(DateTime?))
                && !nonUtc.Contains(p.Name))
            .Select(p => p.Name)
            .ToList();
    }

    public static void MarkUtc(Type entityType, IEnumerable rows, EntityViewMeta? viewMeta, HashSet<object>? visited = null)
    {
        visited ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
        var utcNames = new HashSet<string>(GetUtcFields(entityType, viewMeta), StringComparer.OrdinalIgnoreCase);
        var dateProps = entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite && utcNames.Contains(p.Name))
            .ToList();
        var managedProps = ManagedPropertyRepository.Instance.GetProperties(entityType)
            .ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var listProps = managedProps.Values.OfType<IListProperty>().ToList();

        foreach (var row in rows)
        {
            if (row == null || !visited.Add(row)) continue;
            var entity = row as ManagedEntity;
            foreach (var prop in dateProps)
            {
                if (prop.GetValue(row) is DateTime dt && dt != default && dt.Kind == DateTimeKind.Unspecified)
                {
                    var utc = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                    if (entity != null && managedProps.TryGetValue(prop.Name, out var mp))
                        entity.LoadPropertyValue(mp, utc);
                    else
                        prop.SetValue(row, utc);
                }
            }
            if (entity != null)
            {
                foreach (var lp in listProps)
                {
                    var mp = (IManagedProperty)lp;
                    if (!entity.HasLoadedProperty(mp)) continue;
                    if (entity.GetPropertyValue(mp) is IEnumerable childRows)
                        MarkUtc(lp.ListEntityType, childRows, PageViewLocator.GetMeta(lp.ListEntityType.Name), visited);
                }
            }
        }
    }
}

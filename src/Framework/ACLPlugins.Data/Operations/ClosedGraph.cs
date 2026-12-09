using ACLPlugins.Core.Framework;

namespace ACLPlugins.Data.Operations;

public static class ClosedGraph
{
    /// <summary>递归封闭整棵对象图；已装载的列表和引用再深入其子实体（按引用去重，防父子环）。</summary>
    public static void SealUnloadedNavigations<T>(IEnumerable<T> items) where T : ManagedEntity
    {
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var entity in items)
            Seal(entity, visited);
    }

    public static void SealUnloadedNavigations(ManagedEntity entity)
    {
        if (entity == null) return;
        Seal(entity, new HashSet<object>(ReferenceEqualityComparer.Instance));
    }

    private static void Seal(ManagedEntity? entity, HashSet<object> visited)
    {
        if (entity == null || !visited.Add(entity)) return;

        foreach (var mp in ManagedPropertyRepository.Instance.GetProperties(entity.GetType()))
        {
            if (mp is IRefEntityProperty)
            {
                if (!entity.HasLoadedProperty(mp))
                    entity.LoadPropertyValue(mp, null);
                else if (entity.GetPropertyValue(mp) is ManagedEntity reference)
                    Seal(reference, visited);
                continue;
            }

            if (mp is not IListProperty) continue;
            if (!entity.HasLoadedProperty(mp))
            {
                entity.LoadPropertyValue(mp, Activator.CreateInstance(mp.PropertyType));
                continue;
            }

            if (entity.GetPropertyValue(mp) is not System.Collections.IEnumerable children)
                continue;

            foreach (var child in children)
            {
                if (child is ManagedEntity nested)
                    Seal(nested, visited);
            }
        }
    }

    /// <summary>
    /// 把结果里（任意层级）类型属于 denied 的子列表置为空集合。只下探已经装载的列表，不为裁剪去查未请求的祖先。
    /// </summary>
    public static void BlankDeniedChildLists(IEnumerable<object> items, IReadOnlySet<string>? denied)
    {
        if (denied == null || denied.Count == 0) return;
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var memo = new Dictionary<Type, bool>();
        foreach (var item in items)
            if (item is ManagedEntity me) BlankDenied(me, denied, visited, memo);
    }

    private static void BlankDenied(ManagedEntity entity, IReadOnlySet<string> denied, HashSet<object> visited, Dictionary<Type, bool> memo)
    {
        if (!visited.Add(entity)) return;
        foreach (var lp in ManagedPropertyRepository.Instance.GetProperties(entity.GetType()).OfType<IListProperty>())
        {
            var mp = (IManagedProperty)lp;
            if (denied.Contains(lp.ListEntityType.Name))
            {
                entity.LoadPropertyValue(mp, Activator.CreateInstance(mp.PropertyType));
                continue;
            }
            // 未装载的祖先列表不要用 CLR getter 去查：查出来会被随后的 Seal 当成已装载留下。
            if (!HasDeniedDescendant(lp.ListEntityType, denied, memo, new HashSet<Type>())) continue;
            if (!entity.HasLoadedProperty(mp)) continue;
            if (entity.GetPropertyValue(mp) is System.Collections.IEnumerable children)
                foreach (var child in children)
                    if (child is ManagedEntity ce) BlankDenied(ce, denied, visited, memo);
        }
    }

    private static bool HasDeniedDescendant(Type type, IReadOnlySet<string> denied, Dictionary<Type, bool> memo, HashSet<Type> path)
    {
        if (memo.TryGetValue(type, out var known)) return known;
        if (!path.Add(type)) return false;
        var result = false;
        foreach (var lp in ManagedPropertyRepository.Instance.GetProperties(type).OfType<IListProperty>())
        {
            if (denied.Contains(lp.ListEntityType.Name) || HasDeniedDescendant(lp.ListEntityType, denied, memo, path))
            {
                result = true;
                break;
            }
        }
        path.Remove(type);
        memo[type] = result;
        return result;
    }
}

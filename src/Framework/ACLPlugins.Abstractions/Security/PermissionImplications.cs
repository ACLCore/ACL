using System;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.Security;

public sealed record PermissionImplication(string Source, string Target);

public interface IPermissionDependencyProvider
{
    IEnumerable<PermissionImplication> GetImplications();
}

public sealed record PermissionExpansion(
    HashSet<string> EffectiveCodes,
    IReadOnlyDictionary<string, IReadOnlySet<string>> Sources);

public interface IPermissionImplications
{
    PermissionExpansion Expand(IEnumerable<string> directPermissions, Func<string, bool>? isEnabled = null);
}

/// <summary>每代 Shell 的不可变权限图。角色仅保存直接授权，包含关系在读取时展开。</summary>
public sealed class PermissionImplications : IPermissionImplications
{
    private readonly Lazy<IReadOnlyDictionary<string, string[]>> _graph;

    public PermissionImplications(IEnumerable<IPermissionDependencyProvider>? providers = null)
    {
        var sources = (providers ?? Array.Empty<IPermissionDependencyProvider>()).ToArray();
        _graph = new(() => Build(sources.SelectMany(p => p.GetImplications())));
    }

    public PermissionExpansion Expand(IEnumerable<string> directPermissions, Func<string, bool>? isEnabled = null)
    {
        var graph = _graph.Value;
        var origins = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var root in directPermissions.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.Ordinal))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.TryPop(out var code))
            {
                if (!seen.Add(code) || (isEnabled != null && !isEnabled(code))) continue;
                if (!origins.TryGetValue(code, out var set)) origins.Add(code, set = new(StringComparer.Ordinal));
                set.Add(root);
                foreach (var target in Dependencies(code, graph)) pending.Push(target);
            }
        }
        return new(origins.Keys.ToHashSet(StringComparer.Ordinal),
            origins.ToDictionary(x => x.Key, x => (IReadOnlySet<string>)x.Value, StringComparer.Ordinal));
    }

    private static IEnumerable<string> Dependencies(string code, IReadOnlyDictionary<string, string[]> graph)
    {
        if (graph.TryGetValue(code, out var targets))
            foreach (var target in targets) yield return target;
        if (PermissionCodes.TryGetParentView(code, out var parent)) yield return parent;
    }

    private static IReadOnlyDictionary<string, string[]> Build(IEnumerable<PermissionImplication> entries)
    {
        var all = entries.ToArray();
        foreach (var entry in all)
            if (!PermissionCodes.TryParse(entry.Source, out _, out _, out _) || !PermissionCodes.TryParse(entry.Target, out _, out _, out _))
                throw new InvalidOperationException($"无效的权限包含关系：{entry.Source} → {entry.Target}");
        var graph = all.GroupBy(x => x.Source, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Target).Distinct(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
        var complete = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        void Visit(string code)
        {
            if (complete.Contains(code)) return;
            if (!active.Add(code)) throw new InvalidOperationException($"权限包含关系存在循环：{code}");
            foreach (var target in Dependencies(code, graph)) Visit(target);
            active.Remove(code);
            complete.Add(code);
        }
        foreach (var code in graph.Keys) Visit(code);
        return graph;
    }
}

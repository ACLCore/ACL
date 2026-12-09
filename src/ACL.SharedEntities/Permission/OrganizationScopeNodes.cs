using System;
using System.Collections.Generic;
using System.Linq;

namespace ACL.SharedEntities;

/// <summary>逐级验证组织边界；缺失或停用的祖先及循环关系均不允许授权。</summary>
public static class OrganizationScopeNodes
{
    public static List<string> Eligible(IEnumerable<SysOrg> source, string orgCode)
    {
        var nodes = source.Where(x => !x.IsDeleted).ToList();
        var root = nodes.FirstOrDefault(x => x.OrgCode == orgCode);
        if (root == null || !root.IsLoginOrg) return new();
        var byId = nodes.ToDictionary(x => x.Id);
        bool Active(SysOrg node, bool requireRoot)
        {
            var seen = new HashSet<long>();
            var found = false;
            while (true)
            {
                if (!node.IsEnabled || !seen.Add(node.Id)) return false;
                if (requireRoot && !found && node.IsLoginOrg && node.Id != root.Id) return false;
                found |= node.Id == root.Id;
                if (node.ParentId == 0) return !requireRoot || found;
                if (!byId.TryGetValue(node.ParentId, out node!)) return false;
            }
        }
        if (!Active(root, false)) return new();
        return nodes.Where(x => Active(x, true)).Select(x => x.OrgCode).ToList();
    }

    /// <summary>数据范围只选择组织边界内的下级节点；登录组织本身不是范围选项。</summary>
    public static List<string> Selectable(IEnumerable<SysOrg> source, string orgCode)
        => Eligible(source, orgCode).Where(code => !string.Equals(code, orgCode, StringComparison.Ordinal)).ToList();

    /// <summary>授权树列出可选下级节点，并继续应用管理权限。</summary>
    public static VisibleScopeNodes Visible(IEnumerable<SysOrg> source, string orgCode, IReadOnlyCollection<string>? managed)
    {
        var rows = source.Where(x => !x.IsDeleted).ToList();
        var codes = Selectable(rows, orgCode);
        if (codes.Count == 0) return new(new(), false);
        var eligible = rows.Where(x => codes.Contains(x.OrgCode)).ToList();
        var coversAll = managed == null || eligible.All(x => managed.Contains(x.OrgCode));
        var nodes = eligible
            .Where(x => managed == null || managed.Contains(x.OrgCode))
            .OrderBy(x => x.SortOrder).ThenBy(x => x.OrgCode, StringComparer.Ordinal)
            .ToList();
        return new(nodes, coversAll);
    }
}

public readonly record struct VisibleScopeNodes(List<SysOrg> Nodes, bool CoversAll);

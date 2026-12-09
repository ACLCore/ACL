using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services;

public sealed partial class UserGroupAppService
{
    /// <summary>按组 Id 批量统计成员数、角色数和组长数（三条分组查询，与组数无关）。</summary>
    public async Task<Dictionary<long, (int Members, int Roles, int Owners)>> CountMembersAndRolesAsync(IEnumerable<long> groupIds)
    {
        var ids = groupIds.Distinct().ToList();
        var result = ids.ToDictionary(id => id, _ => (Members: 0, Roles: 0, Owners: 0));
        if (ids.Count == 0) return result;

        var members = await _db.Queryable<SysUserGroupMember>()
            .Where(m => ids.Contains(m.GroupId))
            .GroupBy(m => m.GroupId)
            .Select(m => new { m.GroupId, Count = SqlFunc.AggregateCount(m.Id) })
            .ToListAsync();
        var owners = await _db.Queryable<SysUserGroupMember>()
            .Where(m => ids.Contains(m.GroupId) && m.MemberType == UserGroupMemberType.Owner)
            .GroupBy(m => m.GroupId)
            .Select(m => new { m.GroupId, Count = SqlFunc.AggregateCount(m.Id) })
            .ToListAsync();
        var roles = await _db.Queryable<SysUserGroupRole>()
            .InnerJoin<SysRole>((gr, r) => gr.RoleId == r.Id)
            .Where((gr, r) => ids.Contains(gr.GroupId) && r.IsDeleted == false)
            .GroupBy((gr, r) => gr.GroupId)
            .Select((gr, r) => new { gr.GroupId, Count = SqlFunc.AggregateCount(gr.Id) })
            .ToListAsync();

        foreach (var m in members) result[m.GroupId] = result[m.GroupId] with { Members = m.Count };
        foreach (var o in owners) result[o.GroupId] = result[o.GroupId] with { Owners = o.Count };
        foreach (var r in roles) result[r.GroupId] = result[r.GroupId] with { Roles = r.Count };
        return result;
    }

    /// <summary>按组批量读取指定范围的节点名称和编码。名称用中文逗号，编码用英文逗号，都按编码排序。</summary>
    public async Task<Dictionary<long, GroupScopeSummary>> LoadScopeNamesAsync(IEnumerable<long> groupIds)
    {
        var ids = groupIds.Distinct().ToList();
        if (ids.Count == 0) return new();

        var scopes = await _db.Queryable<SysUserGroupScope>()
            .Where(x => ids.Contains(x.GroupId) && !x.IsDeleted).ToListAsync();
        var boundaries = (await _db.Queryable<SysUserGroup>().Where(x => ids.Contains(x.Id)).ToListAsync())
            .ToDictionary(x => x.Id, x => x.OrgId);
        scopes = scopes.Where(x => boundaries.TryGetValue(x.GroupId, out var root) && x.NodeCode != root).ToList();
        var codes = scopes.Select(x => x.NodeCode).Distinct().ToList();
        var nodes = codes.Count == 0 ? new List<SysOrg>() : await _db.Queryable<SysOrg>()
            .Where(x => codes.Contains(x.OrgCode) && !x.IsDeleted).ToListAsync();
        var names = nodes.ToDictionary(x => x.OrgCode, x => x.OrgName);
        return scopes.GroupBy(x => x.GroupId).ToDictionary(g => g.Key, g =>
        {
            var ordered = g.OrderBy(x => x.NodeCode).ToList();
            return new GroupScopeSummary(
                string.Join("，", ordered.Select(x => names.GetValueOrDefault(x.NodeCode, x.NodeCode))),
                string.Join(",", ordered.Select(x => x.NodeCode)));
        });
    }
}

public readonly record struct GroupScopeSummary(string Names, string Codes);

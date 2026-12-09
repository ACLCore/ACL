using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>用户可用的组织项信息。支持递归子节点构成级联树。</summary>
    public sealed class UserOrgScopeNode
    {
        public string NodeCode { get; set; } = string.Empty;
        public string NodeName { get; set; } = string.Empty;
        public string NodeType { get; set; } = string.Empty;
        public string NodeTypeName { get; set; } = string.Empty;
        public long NodeId { get; set; }
        public List<UserOrgScopeNode> Children { get; set; } = new();
    }

    public sealed class UserOrgItem
    {
        public string OrgCode { get; set; } = string.Empty;
        public string OrgName { get; set; } = string.Empty;
        public string OrgType { get; set; } = string.Empty;
        public string OrgTypeName { get; set; } = string.Empty;
        public bool IsDefault { get; set; }
        public List<UserOrgScopeNode> ScopeNodes { get; set; } = new();
    }

    /// <summary>
    /// 用户组织授权 → 会话组织。只有 SYS_USER_ORG 中的组织可切换，指定范围节点不会产生登录资格。
    /// 不存在或停用的组织及其下级不能登录。
    /// </summary>
    internal static class UserOrgLookup
    {
        /// <summary>用户可以切换到的会话组织详细列表（去重，默认组织排第一；仅包含已有的有效成员关系）。</summary>
        public static async Task<List<UserOrgItem>> ListOrgsAsync(ISqlSugarClient db, long userId)
        {
            var (links, orgs) = await LoadAsync(db, userId);
            var user = await db.Queryable<SysUser>().InSingleAsync(userId);
            var result = new List<UserOrgItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 按 Id 索引所有组织，用于构建子树
            var byId = orgs.Values.ToDictionary(o => o.Id);

            foreach (var link in links.OrderByDescending(l => l.IsDefault).ThenBy(l => l.Id))
            {
                var session = ResolveSessionOrg(link.OrgId, orgs);
                if (session != null && links.Count(x => x.OrgId == session) == 1 && seen.Add(session))
                {
                    orgs.TryGetValue(session, out var orgObj);

                    // 切换列表只列这个人能进入的节点。平台管理员不看个人范围行。
                    var scopeNodes = BuildChildTree(orgObj, orgs, byId);
                    if (user is not { IsAdmin: true })
                    {
                        var allowed = user == null
                            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                            : await SessionContextPolicy.ListCodesAsync(db, user, session, orgs.Values);
                        scopeNodes = Retain(scopeNodes, allowed);
                    }

                    result.Add(new UserOrgItem
                    {
                        OrgCode = session,
                        OrgName = orgObj?.OrgName ?? session,
                        OrgType = orgObj?.OrgType ?? "",
                        OrgTypeName = orgObj?.OrgTypeName ?? orgObj?.OrgType ?? "",
                        IsDefault = link.IsDefault,
                        ScopeNodes = scopeNodes
                    });
                }
            }

            return result;
        }

        /// <summary>
        /// 构建登录组织下的级联子树。取该组织所有 IdPath 前缀匹配的下级，按 ParentId 递归组装。
        /// </summary>
        private static List<UserOrgScopeNode> BuildChildTree(
            SysOrg? loginOrg,
            IReadOnlyDictionary<string, SysOrg> byCode,
            IReadOnlyDictionary<long, SysOrg> byId)
        {
            if (loginOrg == null) return new List<UserOrgScopeNode>();

            var parentId = loginOrg.Id;
            var parentPath = SysOrgTreeRules.PathOf(loginOrg);

            // 找出该登录组织下的所有启用的后代节点（基于 IdPath 前缀）
            var descendants = byId.Values
                .Where(o => o.IsEnabled
                    && o.Id != parentId
                    && !string.IsNullOrWhiteSpace(o.IdPath)
                    && o.IdPath.StartsWith(parentPath, StringComparison.Ordinal))
                .OrderBy(o => o.SortOrder)
                .ThenBy(o => o.Id)
                .ToList();

            if (descendants.Count == 0) return new List<UserOrgScopeNode>();

            // 将后代节点按 ParentId 分组
            var childrenByParent = descendants.GroupBy(o => o.ParentId)
                .ToDictionary(g => g.Key, g => g.ToList());

            // 递归构建树
            return BuildNodes(parentId, childrenByParent);
        }

        private static List<UserOrgScopeNode> BuildNodes(long parentId, Dictionary<long, List<SysOrg>> childrenByParent)
        {
            if (!childrenByParent.TryGetValue(parentId, out var children))
                return new List<UserOrgScopeNode>();

            var nodes = new List<UserOrgScopeNode>();
            foreach (var child in children)
            {
                var node = new UserOrgScopeNode
                {
                    NodeCode = child.OrgCode,
                    NodeName = child.OrgName,
                    NodeType = child.OrgType ?? "",
                    NodeTypeName = child.OrgTypeName ?? child.OrgType ?? "",
                    NodeId = child.Id,
                    Children = BuildNodes(child.Id, childrenByParent)
                };
                nodes.Add(node);
            }
            return nodes;
        }

        /// <summary>只留下已授权节点。上级没授权时，已授权的下级升到这一层，避免点到不能进的节点。</summary>
        private static List<UserOrgScopeNode> Retain(List<UserOrgScopeNode> nodes, HashSet<string> allowed)
        {
            var kept = new List<UserOrgScopeNode>();
            foreach (var node in nodes)
            {
                var children = Retain(node.Children, allowed);
                if (allowed.Contains(node.NodeCode))
                {
                    node.Children = children;
                    kept.Add(node);
                }
                else
                {
                    kept.AddRange(children);
                }
            }
            return kept;
        }

        /// <summary>用户可以切换到的会话组织编码列表（去重，默认组织对应的排第一）。</summary>
        public static async Task<List<string>> ListOrgIdsAsync(ISqlSugarClient db, long userId)
        {
            var list = await ListOrgsAsync(db, userId);
            return list.Select(o => o.OrgCode).ToList();
        }

        /// <summary>
        /// 会话组织对应的企业：组织自己是公司就用它，否则沿路径取最近的上级公司。
        /// 组织表里没有这个编码、或路径上没有启用的公司时返回 null（令牌不写企业声明）。
        /// </summary>
        public static async Task<string?> ResolveEnterpriseIdAsync(ISqlSugarClient db, string? orgCode)
        {
            if (string.IsNullOrWhiteSpace(orgCode))
                return null;
            var orgs = await db.Queryable<SysOrg>().ToListAsync();
            var byCode = orgs.GroupBy(o => o.OrgCode, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            return ResolveEnterpriseId(orgCode, byCode);
        }

        /// <summary>见 <see cref="ResolveEnterpriseIdAsync"/>。从节点自身往根找第一个启用的公司。</summary>
        internal static string? ResolveEnterpriseId(string code, IReadOnlyDictionary<string, SysOrg> byCode)
        {
            if (string.IsNullOrWhiteSpace(code) || !byCode.TryGetValue(code, out var node))
                return null;

            var byId = byCode.Values.ToDictionary(o => o.Id);
            var path = string.IsNullOrWhiteSpace(node.IdPath) || node.IdPath == "/" ? $"/{node.Id}/" : node.IdPath;
            var chain = path.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => long.TryParse(s, out var id) ? id : 0)
                .Reverse();
            foreach (var id in chain)
            {
                if (!byId.TryGetValue(id, out var ancestor))
                    continue;
                if (!ancestor.IsEnabled)
                    return null;
                if (string.Equals(ancestor.OrgType, "Company", StringComparison.OrdinalIgnoreCase))
                    return ancestor.OrgCode;
            }
            return null;
        }

        /// <summary>登录时的会话组织：默认的有效登录组织，没有默认组织就取第一个可用的。</summary>
        public static async Task<string?> ResolveLoginOrgIdAsync(ISqlSugarClient db, long userId)
        {
            var list = await ListOrgsAsync(db, userId);
            if (list.Count > 0) return list[0].OrgCode;

            return null;
        }

        public static async Task<bool> BelongsToAsync(ISqlSugarClient db, long userId, string orgId)
            => (await ListOrgIdsAsync(db, userId)).Contains(orgId, StringComparer.OrdinalIgnoreCase);

        /// <summary>节点编码 → 会话组织编码。节点停用、或路径上有停用的上级时返回 null。</summary>
        internal static string? ResolveSessionOrg(string code, IReadOnlyDictionary<string, SysOrg> byCode)
        {
            return OrganizationScopeNodes.Eligible(byCode.Values, code).Count > 0 ? code : null;
        }

        private static async Task<(List<SysUserOrg> Links, Dictionary<string, SysOrg> Orgs)> LoadAsync(ISqlSugarClient db, long userId)
        {
            var links = (await db.Queryable<SysUserOrg>()
                .Where(o => o.UserId == userId && o.OrgId != null && !o.IsDeleted)
                .ToListAsync())
                .Where(o => !string.IsNullOrWhiteSpace(o.OrgId))
                .ToList();
            if (links.Count == 0)
                return (links, new Dictionary<string, SysOrg>(StringComparer.Ordinal));
            var orgs = await db.Queryable<SysOrg>().ToListAsync();

            // 批量翻译组织类型为中文名称（如 WORKSHOP -> 车间，LINE -> 产线）
            var terms = await db.Queryable<TaxonomyTerm>()
                .Where(t => !t.IsDeleted)
                .Where(t => SqlFunc.Subqueryable<Taxonomy>()
                    .Where(tax => tax.Id == t.TaxonomyId && tax.Code == "OrgHierarchy" && !tax.IsDeleted).Any())
                .ToListAsync();
            var byCode = terms.GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);
            var byId = terms.ToDictionary(t => t.Id.ToString(), t => t.Name);
            foreach (var o in orgs)
            {
                if (!string.IsNullOrWhiteSpace(o.OrgType))
                {
                    o.LoadOrgTypeName(byCode.GetValueOrDefault(o.OrgType) ?? byId.GetValueOrDefault(o.OrgType));
                }
            }

            return (links, orgs.GroupBy(o => o.OrgCode, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal));
        }
    }
}

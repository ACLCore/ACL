using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACL.SharedEntities
{
    /// <summary>常用组织类型常量（对应分类法 OrgHierarchy 等字典编码）。</summary>
    public static class OrgType
    {
        public const string Company = "Company";
        public const string Plant = "PLANT";
        public const string Dept = "Dept";
    }

    /// <summary>
    /// 组织树。ParentId=0 为根，IdPath 形如 /1/5/9/。OrgCode 就是全系统统一的 OrgId 值，建好后不能改。
    /// </summary>
    [Table("SYS_ORG")]
    [BusinessRules(typeof(SysOrgRules))]
    public partial class SysOrg : BaseEntity, ITreePathEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(IHasOrg.MaxLength)]
        [Display(Name = "组织编码")]
        [NotDuplicate(ErrorMessage = "组织编码不能重复")]
        public partial string OrgCode { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "组织名称")]
        public partial string OrgName { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(50)]
        [Display(Name = "组织类型")]
        public partial string OrgType { get; set; }

        [Computed]
        [Display(Name = "组织类型")]
        public string OrgTypeName => _orgTypeNameKey == OrgType ? _orgTypeName ?? OrgType : OrgType;

        private string? _orgTypeNameKey;
        private string? _orgTypeName;

        public void LoadOrgTypeName(string? name)
        {
            _orgTypeNameKey = OrgType;
            _orgTypeName = name;
        }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "上级组织")]
        public partial long ParentId { get; set; }

        [ManagedProperty(DefaultValue = "/")]
        [MaxLength(500)]
        [Display(Name = "物化路径")]
        public partial string IdPath { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [Display(Name = "可作为登录组织")]
        public partial bool IsLoginOrg { get; set; }

        [MaxLength(500)]
        [Display(Name = "备注")]
        public partial string? Description { get; set; }
    }

    /// <summary>组织管理员只能动自己范围内的节点；树结构规则见 <see cref="SysOrgTreeRules"/>。</summary>
    public static class SysOrgRules
    {
        public static async Task OnSavingAsync(SysOrg entity, DataAction action, IServiceProvider sp)
        {
            var orgs = sp.GetRequiredService<IRepository<SysOrg>>();
            var stored = action is DataAction.Update or DataAction.Delete
                ? await orgs.FindAsync(entity.Id)
                : null;
            var newParentId = stored == null
                ? entity.ParentId
                : action == DataAction.Delete
                    ? stored.ParentId
                    : DirtyValue.Pick(entity, nameof(SysOrg.ParentId), entity.ParentId, stored.ParentId);

            // 已保存组织的上级不可通过普通编辑改变，避免历史业务记录和授权漂移。
            if (stored != null && action == DataAction.Update &&
                newParentId != stored.ParentId)
                throw new ACLPlugins.Abstractions.Routing.ConflictException("已保存组织的上级不可直接修改，请通过组织迁移处理。");
            var guard = SysUserRules.Guard(sp);
            if (guard != null)
                await guard.EnsureCanManageOrgAsync(stored?.Id ?? 0, stored?.ParentId ?? 0, newParentId);

            if (action == DataAction.Delete && stored != null && await sp.GetRequiredService<SqlSugar.ISqlSugarClient>().Queryable<SysUserOrgScope>().AnyAsync(x => x.NodeCode == stored.OrgCode && !x.IsDeleted))
                throw new ACLPlugins.Abstractions.Routing.ConflictException("该节点仍在用户的数据范围中，请先移除授权。");

                if (action == DataAction.Delete && stored != null && await sp.GetRequiredService<SqlSugar.ISqlSugarClient>().Queryable<SysUserGroupScope>().AnyAsync(x => x.NodeCode == stored.OrgCode && !x.IsDeleted))
                    throw new ACLPlugins.Abstractions.Routing.ConflictException("该节点仍在用户组的数据范围中，请先移除授权。");

            if (action == DataAction.Delete && stored != null)
            {
                var db = sp.GetRequiredService<ISqlSugarClient>();
                if (await db.Queryable<SysRoleOrg>().AnyAsync(scope => scope.OrgId == stored.OrgCode && !scope.IsDeleted))
                    throw new ACLPlugins.Abstractions.Routing.ConflictException("该组织仍有角色，请先移除角色范围或删除角色。");
            }

            await SysOrgTreeRules.ApplyOnSaveAsync(
                entity, action, orgs,
                sp.GetRequiredService<IRepository<SysUserOrg>>(),
                sp.GetRequiredService<IRepository<SysUserGroup>>());
        }
    }

    /// <summary>
    /// 组织树规则。ParentId=0 为根，IdPath 在发号后写入。
    /// 部门不能做根，公司和工厂不能挂在部门下面。编码建好后不能改。
    /// </summary>
    public static class SysOrgTreeRules
    {
        public const long RootParentId = 0;

        private static readonly Regex TreeFilterRegex = new(
            @"\btreeCategoryId\s+eq\s+(\d+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool TryReadTreeNodeId(string? filter, out long id)
        {
            id = 0;
            if (string.IsNullOrWhiteSpace(filter))
                return false;
            var match = TreeFilterRegex.Match(filter);
            return match.Success && long.TryParse(match.Groups[1].Value, out id) && id > 0;
        }

        public static string PathOf(SysOrg org) => TreePathMaintenance.PathOf(org);

        public static string BuildIdPath(long id, SysOrg? parent) => TreePathMaintenance.BuildIdPath(id, parent);

        /// <summary>给定编码及其全部下级的编码。IdPath LIKE 前缀走索引，不把整张组织表读进内存。</summary>
        public static async Task<List<string>> DescendantCodesAsync(ISqlSugarClient db, IEnumerable<string> codes)
        {
            var wanted = codes.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.Ordinal).ToList();
            if (wanted.Count == 0) return wanted;
            var result = new HashSet<string>(wanted, StringComparer.Ordinal);
            var roots = await db.Queryable<SysOrg>().Where(o => wanted.Contains(o.OrgCode)).ToListAsync();
            foreach (var path in roots.Select(PathOf).Distinct(StringComparer.Ordinal))
            {
                var below = await db.Queryable<SysOrg>().Where(o => o.IdPath.StartsWith(path)).Select(o => o.OrgCode).ToListAsync();
                result.UnionWith(below);
            }
            return result.ToList();
        }

        public static async Task ApplyOnSaveAsync(
            SysOrg entity,
            DataAction action,
            IRepository<SysOrg> orgs,
            IRepository<SysUserOrg> links,
            IRepository<SysUserGroup> groups)
        {
            if (action == DataAction.Delete)
            {
                await ApplyOnDeleteAsync(entity, orgs, links, groups);
                return;
            }

            entity.OrgCode = (entity.OrgCode ?? "").Trim();
            entity.OrgName = (entity.OrgName ?? "").Trim();
            // 组织编码就是各表的 OrgId；* 是全局行标记，真实组织不能用
            if (ACLPlugins.Data.IHasOrg.IsGlobal(entity.OrgCode))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("组织编码不能是 *（全局标记）。");
            TreePathMaintenance.EnsureId(entity);

            SysOrg? current = null;
            if (action == DataAction.Update)
            {
                current = await orgs.FindAsync(entity.Id);
                if (current != null && !string.Equals(current.OrgCode, entity.OrgCode, StringComparison.Ordinal))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"组织编码建好后不能修改（原编码「{current.OrgCode}」）。");
                // 载荷可能只带部分列：没带 ParentId 时它是缺省值 0，不能当成“移到根”，按库里的上级算（与 SysOrgPageView 的守卫一致）。
                // 显式传 ParentId=0 会标脏，仍然是移到根。
                TreePathMaintenance.KeepStoredParentIfNotSent(entity, current);
            }

            if (entity.ParentId == entity.Id)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能把组织挂到自己下面。");

            SysOrg? parent = null;
            if (entity.ParentId > 0)
            {
                parent = await orgs.FindAsync(entity.ParentId);
                if (parent == null || parent.IsDeleted)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("上级组织不存在或已删除。");
                if (!parent.IsEnabled && entity.IsEnabled)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"上级组织「{parent.OrgCode}」已停用。");
                if (TreePathMaintenance.IsAncestorPath(PathOf(parent), entity.Id))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能把组织挂到自己的下级下面。");
            }

            if (current != null && current.IsEnabled && !entity.IsEnabled)
            {
                var path = PathOf(current);
                var enabledChildren = await orgs.GetCountAsync(o => o.Id != entity.Id && o.IdPath.StartsWith(path) && o.IsEnabled);
                if (enabledChildren > 0)
                    throw new ACLPlugins.Abstractions.Routing.ConflictException($"组织「{entity.OrgCode}」还有启用中的下级组织，请先停用下级。");
            }

            var oldPath = current != null ? PathOf(current) : null;
            entity.IdPath = BuildIdPath(entity.Id, parent);

            if (oldPath != null && !string.Equals(oldPath, entity.IdPath, StringComparison.Ordinal))
                await TreePathMaintenance.RewriteDescendantsAsync(entity, oldPath, orgs);
        }

        // 只认库里的行：提交上来的编码可能是伪造的
        public static async Task ApplyOnDeleteAsync(SysOrg entity, IRepository<SysOrg> orgs, IRepository<SysUserOrg> links, IRepository<SysUserGroup> groups)
        {
            var stored = await orgs.FindAsync(entity.Id);
            if (stored == null) return;
            var id = stored.Id;
            var code = stored.OrgCode;
            var children = await orgs.GetCountAsync(o => o.ParentId == id);
            if (children > 0)
                throw new ACLPlugins.Abstractions.Routing.ConflictException($"组织「{code}」下面还有下级组织，不能删除。");
            var members = await links.GetCountAsync(l => l.OrgId == code);
            if (members > 0)
                throw new ACLPlugins.Abstractions.Routing.ConflictException($"组织「{code}」下面还挂着 {members} 个用户，不能删除。");
            var groupCount = await groups.GetCountAsync(g => g.OrgId == code);
            if (groupCount > 0)
                throw new ACLPlugins.Abstractions.Routing.ConflictException($"组织「{code}」还被 {groupCount} 个用户组引用，不能删除。");
        }
    }
}

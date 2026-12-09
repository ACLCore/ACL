using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Dialects;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    public readonly record struct CodeName(string Code, string Name);

    /// <summary>
    /// 按 Id 批量取角色、用户组、用户的编码与名称（每类一条查询）。审计写入快照与历史行补齐共用。
    /// 绕过软删过滤：已删除的组、角色、用户在审计历史里仍要显示名称。
    /// </summary>
    public static class RbacNameLookup
    {
        public static async Task<Dictionary<long, CodeName>> RolesAsync(ISqlSugarClient db, IEnumerable<long> ids)
        {
            var list = ids.Distinct().ToList();
            if (list.Count == 0) return new Dictionary<long, CodeName>();
            return (await db.Queryable<SysRole>().ClearFilter()
                    .Where(r => list.Contains(r.Id))
                    .Select(r => new { r.Id, r.RoleCode, r.RoleName })
                    .ToListAsync())
                .ToDictionary(r => r.Id, r => new CodeName(r.RoleCode, r.RoleName));
        }

        public static async Task<Dictionary<long, CodeName>> GroupsAsync(ISqlSugarClient db, IEnumerable<long> ids)
        {
            var list = ids.Distinct().ToList();
            if (list.Count == 0) return new Dictionary<long, CodeName>();
            return (await db.Queryable<SysUserGroup>().ClearFilter()
                    .Where(g => list.Contains(g.Id))
                    .Select(g => new { g.Id, g.GroupCode, g.GroupName })
                    .ToListAsync())
                .ToDictionary(g => g.Id, g => new CodeName(g.GroupCode, g.GroupName));
        }

        public static async Task<Dictionary<long, CodeName>> UsersAsync(ISqlSugarClient db, IEnumerable<long> ids)
        {
            var list = ids.Distinct().ToList();
            if (list.Count == 0) return new Dictionary<long, CodeName>();
            return (await db.Queryable<SysUser>().ClearFilter()
                    .Where(u => list.Contains(u.Id))
                    .Select(u => new { u.Id, u.UserCode, u.UserName })
                    .ToListAsync())
                .ToDictionary(u => u.Id, u => new CodeName(u.UserCode, u.UserName));
        }

        /// <summary>
        /// 权限码对应的可读名称：模块 / 页面 / 动作，或模块 / 接口说明、模块 / 工具名。
        /// 目录里没有的码不出现在结果里。比较按序号，区分大小写。只查表，不把目录实体编进本程序集。
        /// </summary>
        public static async Task<Dictionary<string, string>> PermissionTitlesAsync(ISqlSugarClient db, IEnumerable<string> codes)
        {
            var list = codes.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.Ordinal).ToList();
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var d = SqlDialectFactory.Of(db);
            bool Has(string table) => db.DbMaintenance.IsAnyTable(d.PhysicalName(table), false);
            if (list.Count == 0 || !Has("SYS_MODULE")) return map;

            string T(string table) => d.Identifier(table);
            string C(string alias, string column) => $"{alias}.{d.Identifier(column)}";
            var no = d.Boolean(false);

            if (Has("SYS_VIEW_COMMAND") && Has("SYS_PAGE_VIEW"))
            {
                foreach (var row in await QueryTitlesAsync(db, list, $"""
                    SELECT {C("b", "ButtonCode")} AS Code, {C("m", "DisplayName")} AS ModuleName, {C("v", "DisplayName")} AS PageName, {C("b", "DisplayName")} AS ActionName
                    FROM {T("SYS_VIEW_COMMAND")} b
                    INNER JOIN {T("SYS_PAGE_VIEW")} v ON {C("v", "Id")} = {C("b", "PageViewId")} AND {C("v", "IsDeleted")} = {no}
                    INNER JOIN {T("SYS_MODULE")} m ON {C("m", "Id")} = {C("v", "ModuleId")} AND {C("m", "IsDeleted")} = {no}
                    WHERE {C("b", "IsDeleted")} = {no} AND {C("b", "ButtonCode")} IN ({"{0}"})
                    """))
                {
                    if (!map.ContainsKey(row.Code)) map[row.Code] = JoinName(row.ModuleName, row.PageName, row.ActionName);
                }
            }

            if (Has("SYS_MODULE_AI_TOOL"))
            {
                foreach (var row in await QueryTitlesAsync(db, list, $"""
                    SELECT {C("t", "PermissionCode")} AS Code, {C("m", "DisplayName")} AS ModuleName, NULL AS PageName,
                           COALESCE(NULLIF({C("t", "PromptTitle")}, ''), NULLIF({C("t", "ToolDescription")}, ''), {C("t", "ToolName")}) AS ActionName
                    FROM {T("SYS_MODULE_AI_TOOL")} t
                    INNER JOIN {T("SYS_MODULE")} m ON {C("m", "Id")} = {C("t", "ModuleId")} AND {C("m", "IsDeleted")} = {no}
                    WHERE {C("t", "IsDeleted")} = {no} AND {C("t", "PermissionCode")} IN ({"{0}"})
                    """))
                {
                    if (!string.IsNullOrEmpty(row.Code) && !map.ContainsKey(row.Code))
                        map[row.Code] = JoinName(row.ModuleName, row.ActionName);
                }
            }

            if (Has("SYS_MODULE_API"))
            {
                foreach (var row in await QueryTitlesAsync(db, list, $"""
                    SELECT {C("a", "PermissionCode")} AS Code, {C("m", "DisplayName")} AS ModuleName, NULL AS PageName,
                           COALESCE(NULLIF({C("a", "Description")}, ''), {C("a", "MethodName")}) AS ActionName
                    FROM {T("SYS_MODULE_API")} a
                    INNER JOIN {T("SYS_MODULE")} m ON {C("m", "Id")} = {C("a", "ModuleId")} AND {C("m", "IsDeleted")} = {no}
                    WHERE {C("a", "IsDeleted")} = {no} AND {C("a", "PermissionCode")} IN ({"{0}"})
                    """))
                {
                    if (!string.IsNullOrEmpty(row.Code) && !map.ContainsKey(row.Code))
                        map[row.Code] = JoinName(row.ModuleName, row.ActionName);
                }
            }

            return map;
        }

        /// <summary>
        /// 历史审计行（名称列加入之前写的）没有名称快照：按对象/变更项 Id 取当前名称补上，只用于显示，不回写。
        /// 权限码行以前把编码写进了名称，能在目录里对上时改成模块 / 页面 / 动作。已删除的对象查不到时保持为空，界面回落显示编码。
        /// </summary>
        public static async Task FillMissingAuditNamesAsync(ISqlSugarClient db, IReadOnlyCollection<SysRbacAuditLog> rows)
        {
            var permissionRows = rows.Where(r =>
                r.ChangeType == RbacAuditChangeType.RolePermission
                && !string.IsNullOrEmpty(r.SubjectCode)
                && (string.IsNullOrEmpty(r.SubjectName) || string.Equals(r.SubjectName, r.SubjectCode, StringComparison.Ordinal))).ToList();
            if (permissionRows.Count > 0)
            {
                var titles = await PermissionTitlesAsync(db, permissionRows.Select(r => r.SubjectCode));
                foreach (var row in permissionRows)
                {
                    if (titles.TryGetValue(row.SubjectCode, out var title)) row.SubjectName = title;
                }
            }

            var missing = rows.Where(r => string.IsNullOrEmpty(r.TargetName) || string.IsNullOrEmpty(r.SubjectName)).ToList();
            if (missing.Count == 0) return;

            var roleIds = missing.Where(r => r.ChangeType == RbacAuditChangeType.RolePermission).Select(r => r.TargetId)
                .Concat(missing.Where(r => r.ChangeType == RbacAuditChangeType.GroupRole && r.SubjectId.HasValue).Select(r => r.SubjectId!.Value));
            var groupIds = missing.Where(r => r.ChangeType != RbacAuditChangeType.RolePermission).Select(r => r.TargetId);
            var userIds = missing.Where(r => r.ChangeType == RbacAuditChangeType.GroupMember && r.SubjectId.HasValue).Select(r => r.SubjectId!.Value);

            var roles = await RolesAsync(db, roleIds);
            var groups = await GroupsAsync(db, groupIds);
            var users = await UsersAsync(db, userIds);

            foreach (var row in missing)
            {
                if (string.IsNullOrEmpty(row.TargetName))
                {
                    var targets = row.ChangeType == RbacAuditChangeType.RolePermission ? roles : groups;
                    if (targets.TryGetValue(row.TargetId, out var target)) row.TargetName = target.Name;
                }

                if (string.IsNullOrEmpty(row.SubjectName))
                {
                    row.SubjectName = row.ChangeType switch
                    {
                        RbacAuditChangeType.RolePermission => row.SubjectCode,
                        RbacAuditChangeType.GroupRole when row.SubjectId.HasValue && roles.TryGetValue(row.SubjectId.Value, out var role) => role.Name,
                        RbacAuditChangeType.GroupMember when row.SubjectId.HasValue && users.TryGetValue(row.SubjectId.Value, out var user) => user.Name,
                        _ => row.SubjectName
                    };
                }
            }
        }

        private sealed class TitleRow
        {
            public string Code { get; set; } = string.Empty;
            public string? ModuleName { get; set; }
            public string? PageName { get; set; }
            public string? ActionName { get; set; }
        }

        private static async Task<List<TitleRow>> QueryTitlesAsync(ISqlSugarClient db, List<string> codes, string sql)
        {
            var rows = new List<TitleRow>();
            // 显式转数组：Ado 有接收 object 的重载，只读列表会被当成匿名参数对象
            foreach (var batch in SqlInList.Split(db, codes, "c"))
                rows.AddRange(await db.Ado.SqlQueryAsync<TitleRow>(string.Format(sql, batch.Placeholders), batch.Parameters.ToArray()));
            return rows;
        }

        private static string JoinName(params string?[] parts)
        {
            var text = string.Join(" / ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
            return text.Length <= 200 ? text : text[..200];
        }
    }
}

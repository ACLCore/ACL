using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using SqlSugar;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 系统角色管理页面视图（PageView 范式）。
    /// 角色定义功能权限与适用组织；角色组织范围只存于 SysRoleOrg 关系。
    /// </summary>
    public class SysRolePageView : PageView<SysRole>
    {
        protected override void OnGlobal()
        {
            View.DomainName("系统角色管理");
            View.SetEditMode(EditMode.Inline);

            View.AttachChild<SysUserOrgRole>("Members", nameof(SysUserOrgRole.RoleId)).Header("用户").UseView<SysRoleMemberPageView>();
            View.AttachChild<SysUserGroupRole>("RoleGroups", nameof(SysUserGroupRole.RoleId)).Header("用户组").UseView<SysRoleGroupPageView>();
            View.AttachChild<SysPermGrant>("Grants", nameof(SysPermGrant.RoleId)).Header("已授予权限").UseView<SysPermGrantPageView>();

            View.Layout(root => root
                .Row("*", x => x.Master())
                .Row("Auto")
                .Row("*", tabs => tabs.AsTabs()
                    .Child("Members")
                    .Child("RoleGroups")
                    .Child("Grants")));

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddEditCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
                toolbar.AddExportCommand();
                toolbar.AddImportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.RoleCode).Header("角色编码");
            View.BindProperty(p => p.RoleName).Header("角色名称");
        }



        protected override void OnList()
        {
            View.OrderBy(p => p.RoleCode);
            View.EagerLoad(p => p.Organizations);
            View.BindProperty(p => p.RoleCode).Header("角色编码").Required();
            View.BindProperty(p => p.RoleName).Header("角色名称").Required();
            View.BindProperty(p => p.Organizations).Header("所属组织").Required()
                .BindDataSource("Organization.Role").AsLookup()
                .MatchBy(row => row.OrgId)
                .DisplayFrom(row => row.OrganizationNames);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true);
            View.BindProperty(p => p.Description).Header("角色说明");
        }

        protected override void OnDetails()
        {
            View.EagerLoad(p => p.Organizations);
            View.BindProperty(p => p.RoleCode).Header("角色编码").Required();
            View.BindProperty(p => p.RoleName).Header("角色名称").Required();
            View.BindProperty(p => p.Organizations).Header("所属组织").Required()
                .BindDataSource("Organization.Role").AsLookup()
                .MatchBy(row => row.OrgId)
                .DisplayFrom(row => row.OrganizationNames);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
            View.BindProperty(p => p.Description).Header("角色说明");
        }

        protected override async Task OnFetchedAsync(IReadOnlyList<SysRole> items, IServiceProvider sp)
        {
            if (items.Count == 0) return;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var ids = items.Select(x => x.Id).ToList();
            var links = await db.Queryable<SysRoleOrg>().Where(x => ids.Contains(x.RoleId) && !x.IsDeleted).ToListAsync();
            var byRole = links.GroupBy(x => x.RoleId).ToDictionary(g => g.Key, g => g.ToList());
            var codes = links.Select(x => x.OrgId).Where(x => x != IHasOrg.Global).Distinct().ToList();
            var orgs = codes.Count == 0 ? new List<SysOrg>() : await db.Queryable<SysOrg>()
                .Where(x => codes.Contains(x.OrgCode)).ToListAsync();
            var names = orgs.ToDictionary(x => x.OrgCode, x => x.OrgName);
            foreach (var role in items)
            {
                var selected = byRole.GetValueOrDefault(role.Id) ?? new List<SysRoleOrg>();
                role.LoadPropertyValue(SysRole.OrganizationsProperty, selected);
                var scopeCodes = selected.Select(x => x.OrgId).Distinct(StringComparer.Ordinal).ToList();
                role.LoadProperty(SysRole.OrganizationNamesProperty,
                    scopeCodes.Contains(IHasOrg.Global, StringComparer.Ordinal)
                        ? IHasOrg.Global
                        : scopeCodes.Count == 0 ? "未设置" : string.Join("、", scopeCodes.Select(x => names.GetValueOrDefault(x, x))));
            }
        }

        /// <summary>导入列。单个组织编码或 * 会在保存后写入角色组织关系。</summary>
        protected override void OnImport()
        {
            View.BindProperty(p => p.RoleCode).Header("角色编码").Required();
            View.BindProperty(p => p.RoleName).Header("角色名称").Required();
            View.BindProperty(p => p.Organizations).Header("所属组织").Required()
                .BindDataSource("Organization.Role").AsLookup()
                .MatchBy(row => row.OrgId)
                .DisplayFrom(row => row.OrganizationNames);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true);
            View.BindProperty(p => p.Description).Header("角色说明");
        }

    }
}

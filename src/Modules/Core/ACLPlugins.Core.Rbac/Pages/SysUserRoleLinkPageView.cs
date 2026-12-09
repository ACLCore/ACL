using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Commands;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 用户页「所属角色」。关系行上有 UserId，列表按这一列过滤。
    /// </summary>
    public class SysUserRoleLinkPageView : PageView<SysUserOrgRole>
    {
        protected override void OnGlobal()
        {
            View.ViewCode("SysUserRoleLink");
            View.Silent();
            View.DomainName("所属角色");
            View.ShowCheckbox();
            View.ConfigureToolbar(t =>
            {
                t.AddCommand<AddUserRolesHandler>().BindDataSource("User.Roles").RequireParent();
                t.AddDeleteCommand();
                t.AddSaveCommand();
            });
        }

        protected override bool ShouldAddDefaultToolbar() => false;

        protected override void OnList()
        {
            View.BindProperty(p => p.RoleCode).Header("角色编码").Readonly().Sortable(false);
            View.BindProperty(p => p.RoleName).Header("角色名称").Readonly().Sortable(false);
            View.BindProperty(p => p.RoleEnabled).Header("角色状态").AsCheckbox().Readonly().Sortable(false);
            View.BindProperty(p => p.OrganizationName).Header("适用组织").Readonly().Sortable(false);
        }

        protected override async Task OnFetchedAsync(IReadOnlyList<SysUserOrgRole> items, IServiceProvider sp)
        {
            if (items.Count == 0) return;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var roleIds = items.Select(x => x.RoleId).Where(x => x > 0).Distinct().ToList();
            var scopes = await db.Queryable<SysRoleOrg>().Where(x => roleIds.Contains(x.RoleId) && !x.IsDeleted).ToListAsync();
            var codes = scopes.Where(x => x.OrgId != IHasOrg.Global).Select(x => x.OrgId).Distinct().ToList();
            var names = codes.Count == 0
                ? new Dictionary<string, string>()
                : (await db.Queryable<SysOrg>().Where(x => codes.Contains(x.OrgCode) && !x.IsDeleted).ToListAsync())
                    .GroupBy(x => x.OrgCode).ToDictionary(x => x.Key, x => x.First().OrgName ?? x.Key);
            var byRole = scopes.GroupBy(x => x.RoleId).ToDictionary(x => x.Key, x => x.Select(row => row.OrgId).Distinct(StringComparer.Ordinal).ToList());

            foreach (var row in items)
            {
                var roleScopes = byRole.GetValueOrDefault(row.RoleId) ?? new List<string>();
                var display = roleScopes.Contains(IHasOrg.Global, StringComparer.Ordinal)
                    ? IHasOrg.Global
                    : roleScopes.Count == 0 ? "未设置" : string.Join("、", roleScopes.Select(code => names.GetValueOrDefault(code, code)));
                row.LoadProperty(SysUserOrgRole.OrganizationNameProperty, display);
            }
        }

    }
}

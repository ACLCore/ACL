using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.ClientMetaModel.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 用户组管理：维护组、组成员、组角色。权限仍然只在角色上分配。
    /// </summary>
    public class SysUserGroupPageView : PageView<SysUserGroup>
    {
        protected override void OnGlobal()
        {
            View.BindProperty(p => p.Scopes).Header("数据范围").DependsOn(p => p.OrgId)
                .BindDataSource("Organization.Scope").AsLookup()
                .MatchBy(row=>row.NodeCode)
                .DisplayFrom(row=>row.ScopeNames)
                .Parameter("orgId",row=>row.OrgId);
            View.DomainName("用户组管理");
            View.SetEditMode(EditMode.Inline);

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddEditCommand();
                toolbar.AddDeleteCommand();
                toolbar.AddSaveCommand();
                toolbar.AddExportCommand();
                toolbar.AddImportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.GroupCode).Header("用户组编码").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.GroupName).Header("用户组名称").SearchLike();
            View.BindProperty(p => p.OrgId).Header("所属组织")
                .BindDataSource("Organization.Login").AsLookup();
            View.BindProperty(p => p.IsEnabled).Header("状态").AsCheckbox();
        }



        protected override void OnList()
        {
            View.OrderBy(p => p.GroupCode);
            View.BindProperty(p => p.GroupCode).Header("用户组编码").Required();
            View.BindProperty(p => p.GroupName).Header("用户组名称").Required();
            View.BindProperty(p => p.OrgId).Header("所属组织").Required()
                .Readonly(p => p.MemberCount > 0 || p.OwnerCount > 0 || p.RoleCount > 0)
                .BindDataSource("Organization.Login").AsLookup();
            View.BindProperty(p => p.Scopes);
            View.BindProperty(p => p.MemberCount).Header("组员数").Readonly().Sortable(false);
            View.BindProperty(p => p.OwnerCount).Header("组长数").Readonly().Sortable(false);
            View.BindProperty(p => p.RoleCount).Header("角色数").Readonly().Sortable(false);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true);
            View.BindProperty(p => p.Description).Header("说明");
        }

        protected override async Task OnFetchedAsync(IReadOnlyList<SysUserGroup> items, IServiceProvider sp)
        {
            if (items.Count == 0) return;
            var service = sp.GetRequiredService<IUserGroupAppService>();
            var ids = items.Select(g => g.Id).ToList();
            var counts = await service.CountMembersAndRolesAsync(ids);
            var summaries = await service.LoadScopeNamesAsync(ids);
            foreach (var group in items)
            {
                var summary = summaries.GetValueOrDefault(group.Id);
                group.LoadProperty(SysUserGroup.ScopeNamesProperty, string.IsNullOrEmpty(summary.Names) ? "未选择节点" : summary.Names);
                group.LoadProperty(SysUserGroup.ScopeCodesProperty, summary.Codes ?? "");
                if (!counts.TryGetValue(group.Id, out var count)) continue;
                group.LoadProperty(SysUserGroup.MemberCountProperty, count.Members);
                group.LoadProperty(SysUserGroup.OwnerCountProperty, count.Owners);
                group.LoadProperty(SysUserGroup.RoleCountProperty, count.Roles);
            }
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.GroupCode).Header("用户组编码").Required();
            View.BindProperty(p => p.GroupName).Header("用户组名称").Required();
            View.BindProperty(p => p.OrgId).Header("所属组织").Required()
                .Readonly(p => p.MemberCount > 0 || p.OwnerCount > 0 || p.RoleCount > 0)
                .BindDataSource("Organization.Login").AsLookup();
            View.BindProperty(p => p.Scopes);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true);
            View.BindProperty(p => p.Description).Header("说明").AsMemo();

            View.BindChildProperty(p => p.Members).Header("组员");
            View.BindChildProperty(p => p.Roles).Header("组角色");

        }

        /// <summary>导入列。所属组织填登录组织编码。数据范围不在模板里，新建组为指定节点。</summary>
        protected override void OnImport()
        {
            View.BindProperty(p => p.GroupCode).Header("用户组编码").Required();
            View.BindProperty(p => p.GroupName).Header("用户组名称").Required();
            View.BindProperty(p => p.OrgId).Header("所属组织").Required();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true);
            View.BindProperty(p => p.Description).Header("说明");
        }
    }
}

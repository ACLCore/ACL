using ACLPlugins.Core.Users.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Users
{
    /// <summary>
    /// 用户页“所属组织”子表。保存规则见 <see cref="SysUserOrgRules"/>。
    /// 数据范围与用户组共用范围格子和查找弹窗。
    /// </summary>
    public class SysUserOrgPageView : PageView<SysUserOrg>
    {
        protected override void OnGlobal()
        {
            View.BindProperty(p => p.Scopes).Header("数据范围").DependsOn(p => p.OrgId)
                .BindDataSource<OrganizationScopeDataSource>().AsLookup()
                .MatchBy(row=>row.NodeCode)
                .DisplayFrom(row=>row.ScopeNames)
                .Parameter("orgId",row=>row.OrgId);
            View.DomainName("组织授权");
            View.SetEditMode(EditMode.Dialog);
            View.ShowCheckbox();
            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCommand<Commands.AddUserOrgsHandler>().BindDataSource("Organization.Login").RequireParent();
                toolbar.AddCommand<Commands.SetDefaultUserOrgHandler>().RequireParent();
                toolbar.AddEditCommand("配置授权");
                toolbar.AddDeleteCommand();
                // 新增（含弹窗多选）、删除都先只改表格，点「保存」才提交
                toolbar.AddSaveCommand();
            });
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.OrgId).Header("组织")
                .BindDataSource<LoginOrganizationDataSource>().AsLookup();
            View.BindProperty(p => p.Scopes);
            View.BindProperty(p => p.IsDefault).Header("默认组织").AsCheckbox().Readonly();
            View.BindProperty(p => p.IsOrgAdmin).Header("组织管理员").AsCheckbox();
        }

        protected override async Task OnFetchedAsync(IReadOnlyList<SysUserOrg> items, IServiceProvider sp)
        {
            if (items.Count == 0) return;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var ids = items.Select(x => x.Id).ToList();
            var scopes = await db.Queryable<SysUserOrgScope>().Where(x => ids.Contains(x.UserOrgId) && !x.IsDeleted).ToListAsync();
            var boundaries = items.ToDictionary(x => x.Id, x => x.OrgId);
            scopes = scopes.Where(x => x.NodeCode != boundaries[x.UserOrgId]).ToList();
            var codes = scopes.Select(x => x.NodeCode).Distinct().ToList();
            var nodes = codes.Count == 0 ? new List<SysOrg>() : await db.Queryable<SysOrg>()
                .Where(x => codes.Contains(x.OrgCode) && !x.IsDeleted).ToListAsync();
            var names = nodes.ToDictionary(x => x.OrgCode, x => x.OrgName);
            var summary = scopes.GroupBy(x => x.UserOrgId).ToDictionary(g => g.Key, g =>
            {
                var ordered = g.OrderBy(x => x.NodeCode).ToList();
                return (
                    Names: string.Join("，", ordered.Select(x => names.GetValueOrDefault(x.NodeCode, x.NodeCode))),
                    Codes: string.Join(",", ordered.Select(x => x.NodeCode)));
            });
            foreach (var item in items)
            {
                var found = summary.GetValueOrDefault(item.Id);
                item.LoadProperty(SysUserOrg.ScopeNamesProperty, string.IsNullOrEmpty(found.Names) ? "未选择节点" : found.Names);
                item.LoadProperty(SysUserOrg.ScopeCodesProperty, found.Codes ?? "");
            }
        }

        protected override void OnDetails()
        {

            View.BindProperty(p => p.UserId).Header("所属用户").Readonly();
            View.BindProperty(p => p.OrgId).Header("组织").Required()
                .BindDataSource<LoginOrganizationDataSource>().AsLookup();
            View.BindProperty(p => p.Scopes);
            View.BindProperty(p => p.IsDefault).Header("默认组织").AsCheckbox().Readonly();
            View.BindProperty(p => p.IsOrgAdmin).Header("组织管理员").AsCheckbox();
        }

    }
}

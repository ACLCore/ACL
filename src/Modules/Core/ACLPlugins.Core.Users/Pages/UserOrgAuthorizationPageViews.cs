using ACLPlugins.Core.Users.Services;
using System;
using System.Linq;
using SqlSugar;
using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Users;

public class SysUserOrgScopePageView : PageView<SysUserOrgScope>
{
    protected override void OnGlobal()
    {
        View.DomainName("指定组织节点");
        View.ConfigureToolbar(t => { t.AddCommand<Commands.AddUserOrgScopesHandler>().BindDataSource("UserOrganization.Scope").RequireParent(); t.AddDeleteCommand(); t.AddSaveCommand(); });
    }
    protected override IQueryable<SysUserOrgScope> OnQuerying(IQueryable<SysUserOrgScope> query, string? filter, IServiceProvider sp)
        => query.Where(row => !SqlFunc.Subqueryable<SysUserOrg>()
            .Where(parent => parent.Id == row.UserOrgId && parent.OrgId == row.NodeCode).Any());

    protected override void OnList() => Fields();
    protected override void OnDetails() => Fields();
    private void Fields() => View.BindProperty(x => x.NodeCode).Header("组织节点（只授权选中节点）").Required()
        .BindDataSource<UserOrganizationScopeDataSource>().AsLookup()
        .Parameter("userOrgId",row=>row.UserOrgId);
}

using ACLPlugins.Core.Rbac.Services;
using System;
using System.Linq;
using SqlSugar;
using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
namespace ACLPlugins.Core.Rbac;
public class SysUserGroupScopePageView : PageView<SysUserGroupScope>
{
    protected override void OnGlobal()
    {
        View.DomainName("指定组织节点");
        View.ConfigureToolbar(t => { t.AddCommand<Commands.AddGroupScopesHandler>().BindDataSource("UserGroup.Scope").RequireParent(); t.AddDeleteCommand(); t.AddSaveCommand(); });
    }
    protected override IQueryable<SysUserGroupScope> OnQuerying(IQueryable<SysUserGroupScope> query, string? filter, IServiceProvider sp)
        => query.Where(row => !SqlFunc.Subqueryable<SysUserGroup>()
            .Where(parent => parent.Id == row.GroupId && parent.OrgId == row.NodeCode).Any());

    protected override void OnList() => Fields();
    protected override void OnDetails() => Fields();
    private void Fields() => View.BindProperty(x => x.NodeCode).Header("组织节点（只授权选中节点）").Required()
        .BindDataSource<GroupScopeDataSource>().AsLookup()
        .Parameter("groupId",row=>row.GroupId);
}

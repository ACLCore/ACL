using System;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 角色页「用户组」子表。数据仍是 SysUserGroupRole，列从用户组侧展示。
    /// </summary>
    public class SysRoleGroupPageView : PageView<SysUserGroupRole>
    {
        protected override void OnGlobal()
        {
            View.ViewCode("SysRoleGroup");
            View.Silent();
            View.DomainName("角色的用户组");

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
            });
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.GroupId).Header("用户组")
                .BindDataSource("SysUserGroup").AsLookup();
            View.BindProperty(p => p.GroupName).Header("组名称").Readonly();
            View.BindProperty(p => p.GroupEnabled).Header("状态").AsCheckbox().Readonly();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.RoleId).Header("所属角色").Readonly();
            View.BindProperty(p => p.GroupId).Header("用户组").Required()
                .BindDataSource("SysUserGroup").AsLookup();
            View.BindProperty(p => p.GroupName).Header("组名称").Readonly();
        }

    }
}

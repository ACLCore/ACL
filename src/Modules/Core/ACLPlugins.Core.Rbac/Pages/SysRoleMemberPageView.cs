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
    /// 角色页「用户」。关系行上有 RoleId，只列出直接分到该角色的人。
    /// </summary>
    public class SysRoleMemberPageView : PageView<SysUserOrgRole>
    {
        protected override void OnGlobal()
        {
            View.ViewCode("SysRoleMember");
            View.Silent();
            View.DomainName("角色的用户");
            View.ShowCheckbox();
            View.ConfigureToolbar(t =>
            {
                t.AddCommand<AddRoleUsersHandler>().BindDataSource("Role.Users").RequireParent();
                t.AddDeleteCommand();
                t.AddSaveCommand();
            });
        }

        protected override bool ShouldAddDefaultToolbar() => false;

        protected override void OnList()
        {
            View.BindProperty(p => p.UserCode).Header("用户账号").Readonly();
            View.BindProperty(p => p.UserName).Header("用户姓名").Readonly();
        }
    }
}

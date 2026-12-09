using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Commands;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 用户组角色（组详情页签）。保存规则见 <see cref="SysUserGroupRoleRules"/>。
    /// </summary>
    public class SysUserGroupRolePageView : PageView<SysUserGroupRole>
    {
        protected override void OnGlobal()
        {
            View.DomainName("用户组角色");

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCommand<AssignGroupRolesHandler>().BindDataSource("UserGroup.Roles").RequireParent();
                toolbar.AddDeleteCommand();
                // 新增（含弹窗多选）、删除都先只改表格，点「保存」才提交
                toolbar.AddSaveCommand();
            });
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.RoleCode).Header("角色编码").Readonly().Sortable(false);
            View.BindProperty(p => p.RoleName).Header("角色名称").Readonly().Sortable(false);
            View.BindProperty(p => p.CreatedAt).Header("分配时间").AsDateTime().Readonly();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.RoleCode).Header("角色编码").Readonly();
            View.BindProperty(p => p.RoleName).Header("角色名称").Readonly();
        }

    }
}

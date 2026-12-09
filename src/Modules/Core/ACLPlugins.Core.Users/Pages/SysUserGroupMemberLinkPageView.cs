using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Users.Commands;
using ACLPlugins.Data;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Users
{
    /// <summary>
    /// 用户页「所属组」子表。标准 PageView 范式，数据源为 SysUserGroupMember。
    /// </summary>
    public class SysUserGroupMemberLinkPageView : PageView<SysUserGroupMember>
    {
        protected override void OnGlobal()
        {
            View.ViewCode("SysUserGroupMemberLink");
            View.Silent();
            View.DomainName("所属组");
            View.ShowCheckbox();

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCommand<AddUserToGroupsHandler>().BindDataSource("SysUserGroup").RequireParent();
                toolbar.AddDeleteCommand();
                // 新增（含弹窗多选）、删除都先只改表格，点「保存」才提交
                toolbar.AddSaveCommand();
            });
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.GroupCode).Header("组编码").Readonly();
            View.BindProperty(p => p.GroupName).Header("组名称").Readonly();
            View.BindProperty(p => p.GroupOrgText).Header("所属组织").Readonly().Sortable(false);
            View.BindProperty(p => p.GroupEnabled).Header("状态").AsCheckbox().Readonly();
            View.BindProperty(p => p.CreatedAt).Header("加入时间").AsDateTime().Readonly();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.GroupCode).Header("组编码").Readonly();
            View.BindProperty(p => p.GroupName).Header("组名称").Readonly();
            View.BindProperty(p => p.GroupOrgText).Header("所属组织").Readonly();
        }

    }
}

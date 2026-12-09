using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Users
{
    /// <summary>
    /// 系统用户管理页面视图。保存规则见 <see cref="SysUserRules"/>，密码哈希见 <see cref="Services.PasswordHashMiddleware"/>。
    /// </summary>
    public class SysUserPageView : PageView<SysUser>
    {
        protected override void OnGlobal()
        {
            View.DomainName("系统用户管理");
            View.SetEditMode(EditMode.Dialog);

            View.BindChildProperty(p => p.UserOrgs).Header("所属组织");
            View.BindChildProperty(p => p.UserRoles).Header("所属角色").UseViewCode("SysUserRoleLink");
            View.AttachChild<SysUserGroupMember>("UserGroups", nameof(SysUserGroupMember.UserId)).Header("所属组").UseView<SysUserGroupMemberLinkPageView>();

            View.Layout(root => root
                .Row("*", x => x.Master())
                .Row("Auto")
                .Row("*", tabs => tabs.AsTabs()
                    .Child(p => p.UserOrgs)
                    .Child(p => p.UserRoles)
                    .Child("UserGroups")));

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
                toolbar.AddExportCommand();
                toolbar.AddImportCommand();

                // 账号安全操作：管理员重置密码（可要求下次登录改密）、解除登录失败锁定
                toolbar.AddCommand<Commands.ResetUserPasswordHandler>();
                toolbar.AddCommand<Commands.UnlockUserHandler>();

                // 登录安全（密码策略、锁定）是用户模块登记的站点设置节 PasswordPolicySettings
                toolbar.AddCommand("OpenLoginSecurity", "登录安全设置")
                       .HasIcon("fluent:shield-lock-16-regular")
                       .WithCommandJs("/_content/ACLPlugins.Core.Users/commands/OpenLoginSecurityCommand.js?v=2");
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.UserCode).Header("用户账号").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.UserName).Header("用户姓名").SearchLike();
            View.BindProperty(p => p.IsEnabled).Header("状态").AsCheckbox();
        }



        protected override void OnList()
        {
            View.BindProperty(p => p.UserCode).Header("用户账号");
            View.BindProperty(p => p.UserName).Header("用户姓名");
            View.BindProperty(p => p.Email).Header("电子邮箱");
            View.BindProperty(p => p.Phone).Header("联系电话");
            View.BindProperty(p => p.IsAdmin).Header("超级管理员").AsCheckbox();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
            View.BindProperty(p => p.ExpireTime).Header("账号有效期截止").AsDate();
            View.BindProperty(p => p.IsLocked).Header("锁定状态").AsCheckbox().Readonly();
            View.BindProperty(p => p.LockoutUntil).Header("锁定截止").AsDateTime().Readonly();
            View.BindProperty(p => p.AccessFailedCount).Header("密码错误次数").Readonly();
            View.BindProperty(p => p.MustChangePassword).Header("下次登录改密").AsCheckbox();
            View.BindProperty(p => p.CreatedAt).Header("创建时间").AsDateTime();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.UserCode).Header("用户账号").Required();
            View.BindProperty(p => p.UserName).Header("用户姓名").Required();
            View.BindProperty(p => p.PasswordHash).Header("初始密码").AsPassword().Required().ReadonlyOnUpdate();
            View.BindProperty(p => p.Email).Header("电子邮箱");
            View.BindProperty(p => p.Phone).Header("联系电话");
            View.BindProperty(p => p.IsAdmin).Header("超级管理员").AsCheckbox().DefaultValue(false);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true);
            View.BindProperty(p => p.ExpireTime).Header("账号有效期截止").AsDate();
            View.BindProperty(p => p.MustChangePassword).Header("下次登录必须修改密码").AsCheckbox().DefaultValue(false);
            View.BindProperty(p => p.Description).Header("备注描述");
        }

        /// <summary>
        /// 导入列。初始密码是明文，保存时由密码中间件哈希。
        /// 不导入超级管理员、安全戳、锁定次数和密码哈希本身。
        /// </summary>
        protected override void OnImport()
        {
            View.BindProperty(p => p.UserCode).Header("用户账号").Required();
            View.BindProperty(p => p.UserName).Header("用户姓名").Required();
            View.BindProperty(p => p.PasswordHash).Header("初始密码").Required();
            View.BindProperty(p => p.Email).Header("电子邮箱");
            View.BindProperty(p => p.Phone).Header("联系电话");
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true);
            View.BindProperty(p => p.ExpireTime).Header("账号有效期截止").AsDate();
            View.BindProperty(p => p.MustChangePassword).Header("下次登录必须修改密码").AsCheckbox().DefaultValue(false);
            View.BindProperty(p => p.Description).Header("备注描述");
        }

    }
}


using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Users
{
    /// <summary>
    /// 登录日志（只读）。只由认证服务追加；页面不提供新增/修改/删除，网关直接调用也会被拒绝。
    /// </summary>
    public class SysLoginLogPageView : PageView<SysLoginLog>
    {
        protected override void OnGlobal()
        {
            View.DomainName("登录日志");

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddExportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.UserCode).Header("登录账号").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Provider).Header("来源");
            View.BindProperty(p => p.IsSuccess).Header("是否成功").AsCheckbox();
            View.BindProperty(p => p.ClientIp).Header("IP").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.LoginTime).Header("登录时间").SearchDateTimeRange();
        }

        protected override void OnList()
        {
            View.OrderByDescending(p => p.LoginTime);
            View.BindProperty(p => p.LoginTime).Header("登录时间").AsDateTime().Readonly();
            View.BindProperty(p => p.UserCode).Header("登录账号").Readonly();
            View.BindProperty(p => p.UserName).Header("用户名称").Readonly();
            View.BindProperty(p => p.Provider).Header("来源").Readonly();
            View.BindProperty(p => p.IsSuccess).Header("是否成功").AsCheckbox().Readonly();
            View.BindProperty(p => p.FailCode).Header("失败代码").Readonly();
            View.BindProperty(p => p.FailReason).Header("失败原因").Readonly();
            View.BindProperty(p => p.ClientIp).Header("IP").Readonly();
            View.BindProperty(p => p.UserAgent).Header("客户端").Readonly();
        }
    }
}
